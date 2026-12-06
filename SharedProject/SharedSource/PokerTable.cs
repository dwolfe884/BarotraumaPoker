using System.Globalization;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using PokerMod.Poker;

namespace PokerMod;

public partial class PokerTable : ItemComponent
{
#if CLIENT
    private const byte SingleplayerSessionId = 0;
#elif SERVER
    private const float WalletSyncIntervalSeconds = 0.5f;
    private float walletSyncTimer;
#endif

    private readonly PokerTableState tableState = new();

    public PokerTable(Item item, ContentXElement element) : base(item, element)
    {
        InitProjectSpecific(element);
    }

    public override bool Select(Character character)
    {
        if (!base.Select(character)) { return false; }

        if (character != null)
        {
            TryJoinTable(character);
        }

        return true;
    }

#if SERVER
    public override void Update(float deltaTime, Camera cam)
    {
        walletSyncTimer += deltaTime;
        if (walletSyncTimer < WalletSyncIntervalSeconds) { return; }
        walletSyncTimer = 0f;

        bool changed = FreeDisconnectedSeats();
        if (RefreshServerSeatWallets())
        {
            changed = true;
        }

        if (changed)
        {
            SyncTableAndSeatsToClients();
        }

        if (!HasAnyOccupiedSeat())
        {
            IsActive = false;
        }
    }
#endif

    public void StartNewHand(byte? requestingSessionId = null)
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        tableState.SetIsCampaign(GameMain.GameSession?.Campaign != null);

#if SERVER
        bool seatsChanged = FreeDisconnectedSeats();
        if (RefreshServerSeatWallets())
        {
            seatsChanged = true;
        }

        if (seatsChanged)
        {
            SyncTableAndSeatsToClients();
        }

        if (!requestingSessionId.HasValue || !tableState.IsHost(requestingSessionId.Value))
        {
            return;
        }
#endif

        if (tableState.IsGameStarted)
        {
            return;
        }

        // Runs in singleplayer and on the server: deal 2 hole cards to every seated player and start PreFlop
        tableState.StartNewHand();

#if SERVER
        if (GameMain.Server == null) { return; }

        // Sync PreFlop state first so clients clear any previous community cards before dealing fresh hole cards
        SyncTableAndSeatsToClients();

        var connectedClients = GameMain.Server.ConnectedClients;
        foreach (PokerSeatState seat in tableState.Seats)
        {
            if (!seat.IsOccupied) { continue; }

            string seatPlayerName = seat.PlayerName ?? $"Seat {seat.SeatIndex + 1}";
            var slots = seat.CardSlots;

            foreach (Client client in connectedClients)
            {
                bool isSeatOwner = seat.OwnerSessionId == client.SessionId;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].Card is not Card card) { continue; }

                    // Send the rank+suit of a card only if it is their card
                    if (isSeatOwner)
                    {
                        Plugin.GameNetwork.SendToClient(
                            client,
                            PokerNetHeader.CardDealt,
                            new CardDealt(item.ID, seat.SeatIndex, seatPlayerName, i, card.Rank, card.Suit));
                    }
                    // If it's not their card, just tell them that a card was delt to another player
                    // This makes sure each client sees how many cards each other player has without knowing
                    // their values
                    else
                    {
                        Plugin.GameNetwork.SendToClient(
                            client,
                            PokerNetHeader.HiddenCardDealt,
                            new HiddenCardDealt(item.ID, seat.SeatIndex, seatPlayerName, i));
                    }
                }
            }
        }
#endif
    }

    public void ProcessPlayerAction(PokerPlayerAction action, int requestedAmount, byte? requestingSessionId = null)
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        bool isCampaign = GameMain.GameSession?.Campaign != null;
        tableState.SetIsCampaign(isCampaign);

#if SERVER
        if (GameMain.Server == null || !requestingSessionId.HasValue) { return; }

        if (FreeDisconnectedSeats())
        {
            SyncTableAndSeatsToClients();
        }

        if (!tableState.IsPlayersTurn(requestingSessionId.Value))
        {
            return;
        }

        Client? requestingClient = FindConnectedClient(requestingSessionId.Value);
        if (requestingClient == null) { return; }

        RefreshServerSeatWallets();
#endif

        if (!tableState.IsGameStarted || tableState.CurrentTurnSeatIndex is not int turnSeatIndex)
        {
            return;
        }

        PokerSeatState seat = tableState.Seats[turnSeatIndex];

        if (action == PokerPlayerAction.Fold)
        {
            var (handEnded, winnerSeatIndex, awardedPot) = tableState.FoldSeatAndAdvanceTurn(turnSeatIndex);

            if (handEnded)
            {
                if (winnerSeatIndex is int winIdx)
                {
                    PokerSeatState winnerSeat = tableState.Seats[winIdx];
                    if (awardedPot > 0 && isCampaign)
                    {
                        GiveToAuthoritativeWallet(awardedPot, winnerSeat.OwnerSessionId);
                    }

                    string winnerName = winnerSeat.PlayerName ?? $"Seat {winIdx + 1}";
                    string shortStatus = awardedPot > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk (opponents folded)", winnerName, awardedPot)
                        : $"{winnerName} won (opponents folded)";
                    tableState.SetStatusMessage(shortStatus);

                    string chatMsg = awardedPot > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk at {2} (all other players folded)", winnerName, awardedPot, GetTableDisplayName())
                        : $"{winnerName} won the hand at {GetTableDisplayName()} (all other players folded)";
                    SendTableChatMessage(chatMsg);
                }
            }
            else if (tableState.IsBettingRoundComplete())
            {
                AdvanceAfterBettingRound(isCampaign);
            }

#if SERVER
            RefreshServerSeatWallets();
            SyncTableAndSeatsToClients();
#elif CLIENT
            seat.WalletBalance = GetLocalWalletBalance();
#endif
            return;
        }

        int callAmount = tableState.GetCallAmount(turnSeatIndex);
        int amountToDeduct = 0;
        bool isAllIn = false;

        switch (action)
        {
            case PokerPlayerAction.Check:
                if (callAmount > 0) { return; }
                break;

            case PokerPlayerAction.Call:
                if (callAmount <= 0) { return; }
                if (isCampaign)
                {
                    int available = GetAuthoritativeBalance(requestingSessionId);
                    amountToDeduct = Math.Min(callAmount, available);
                    if (amountToDeduct <= 0) { return; }
                    isAllIn = amountToDeduct >= available;
                }
                else
                {
                    amountToDeduct = Math.Clamp(callAmount, PokerTableState.NonCampaignMinBet, PokerTableState.NonCampaignMaxBet);
                }
                break;

            case PokerPlayerAction.Raise:
                int minRaise = Math.Max(PokerTableState.NonCampaignMinBet, callAmount + 1);
                int maxRaise = isCampaign
                    ? GetAuthoritativeBalance(requestingSessionId)
                    : PokerTableState.NonCampaignMaxBet;
                if (maxRaise < minRaise) { return; }
                amountToDeduct = Math.Clamp(requestedAmount, minRaise, maxRaise);
                isAllIn = isCampaign && amountToDeduct >= maxRaise;
                break;

            default:
                return;
        }

        if (amountToDeduct > 0 && isCampaign)
        {
            if (!TryDeductAuthoritativeWallet(amountToDeduct, requestingSessionId))
            {
                return;
            }
        }

        tableState.RecordPlayerBet(turnSeatIndex, action, amountToDeduct, isAllIn);

        if (tableState.IsBettingRoundComplete())
        {
            AdvanceAfterBettingRound(isCampaign);
        }
        else
        {
            tableState.AdvanceTurnFrom(turnSeatIndex);
        }

#if SERVER
        RefreshServerSeatWallets();
        SyncTableAndSeatsToClients();
#elif CLIENT
        seat.WalletBalance = GetLocalWalletBalance();
#endif
    }

    public void LeaveTable(byte? requestingSessionId = null)
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        bool isCampaign = GameMain.GameSession?.Campaign != null;
        tableState.SetIsCampaign(isCampaign);

        byte sessionId;
#if SERVER
        if (GameMain.Server == null || !requestingSessionId.HasValue) { return; }

        if (FreeDisconnectedSeats())
        {
            SyncTableAndSeatsToClients();
        }

        sessionId = requestingSessionId.Value;
#elif CLIENT
        sessionId = SingleplayerSessionId;
#else
        return;
#endif

        PokerSeatState? targetSeat = null;
        foreach (PokerSeatState s in tableState.Seats)
        {
            if (s.OwnerSessionId == sessionId)
            {
                targetSeat = s;
                break;
            }
        }

        if (targetSeat == null) { return; }

        int seatIndex = targetSeat.SeatIndex;
        bool inActiveHand = tableState.IsGameStarted && targetSeat.IsInCurrentHand;

        // During an active hand, players dealt into the hand may only leave on their turn (folding and unassigning)
        if (inActiveHand)
        {
            if (tableState.CurrentTurnSeatIndex != seatIndex || targetSeat.HasFolded)
            {
                return;
            }
        }

        string leavingName = targetSeat.PlayerName ?? $"Seat {seatIndex + 1}";

        if (inActiveHand)
        {
            var (handEnded, winnerSeatIndex, awardedPot) = tableState.FoldSeatAndAdvanceTurn(seatIndex);
            tableState.ClearSeat(seatIndex);

            SendTableChatMessage($"{leavingName} left {GetTableDisplayName()}");

            if (handEnded)
            {
                if (winnerSeatIndex is int winIdx)
                {
                    PokerSeatState winnerSeat = tableState.Seats[winIdx];
                    if (awardedPot > 0 && isCampaign)
                    {
                        GiveToAuthoritativeWallet(awardedPot, winnerSeat.OwnerSessionId);
                    }

                    string winnerName = winnerSeat.PlayerName ?? $"Seat {winIdx + 1}";
                    string shortStatus = awardedPot > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk (opponents folded)", winnerName, awardedPot)
                        : $"{winnerName} won (opponents folded)";
                    tableState.SetStatusMessage(shortStatus);

                    string chatMsg = awardedPot > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk at {2} (all other players folded)", winnerName, awardedPot, GetTableDisplayName())
                        : $"{winnerName} won the hand at {GetTableDisplayName()} (all other players folded)";
                    SendTableChatMessage(chatMsg);
                }
            }
            else if (tableState.IsBettingRoundComplete())
            {
                AdvanceAfterBettingRound(isCampaign);
            }
        }
        else
        {
            tableState.ClearSeat(seatIndex);
            SendTableChatMessage($"{leavingName} left {GetTableDisplayName()}");
        }

#if SERVER
        RefreshServerSeatWallets();
        SyncTableAndSeatsToClients();
        if (!HasAnyOccupiedSeat())
        {
            IsActive = false;
        }
#elif CLIENT
        OnSingleplayerSeatLeft();
#endif
    }

    private void AdvanceAfterBettingRound(bool isCampaign)
    {
        // Advance street(s): Flop (3) -> Turn (1) -> River (1) -> Showdown.
        // If all remaining players are all-in, automatically run out the remaining streets to Showdown.
        while (true)
        {
            var newlyDealtCommunity = tableState.AdvanceStage();

#if SERVER
            foreach (var (slotIndex, card) in newlyDealtCommunity)
            {
                Plugin.GameNetwork.Broadcast(
                    PokerNetHeader.CommunityCardDealt,
                    new CommunityCardDealt(item.ID, slotIndex, card.Rank, card.Suit, IsNewlyDealt: true));
            }
#endif

            if (tableState.Stage == PokerStage.Showdown)
            {
                ResolveShowdown(isCampaign);
                return;
            }

            if (!tableState.ShouldRunOutBoardToShowdown() && tableState.CurrentTurnSeatIndex.HasValue)
            {
                return;
            }
        }
    }

    private void ResolveShowdown(bool isCampaign)
    {
#if SERVER
        // Broadcast all remaining active players' hole cards face-up to all clients so everyone can judge the hands
        foreach (PokerSeatState seat in tableState.Seats)
        {
            if (!seat.IsActiveInHand) { continue; }

            var slots = seat.CardSlots;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Card is not Card card) { continue; }
                Plugin.GameNetwork.Broadcast(
                    PokerNetHeader.ShowdownCardRevealed,
                    new ShowdownCardRevealed(item.ID, seat.SeatIndex, i, card.Rank, card.Suit, IsNewlyRevealed: true));
            }
        }
#endif

        ShowdownResult result = tableState.EvaluateShowdown();
        if (result.WinnerSeatIndices.Count == 0)
        {
            return;
        }

        int winnerCount = result.WinnerSeatIndices.Count;
        int baseShare = result.TotalPot / winnerCount;
        int remainder = result.TotalPot % winnerCount;

        var winnerNames = new List<string>(winnerCount);
        for (int i = 0; i < winnerCount; i++)
        {
            PokerSeatState winnerSeat = tableState.Seats[result.WinnerSeatIndices[i]];
            int payout = baseShare + (i < remainder ? 1 : 0);

            if (payout > 0 && isCampaign)
            {
                GiveToAuthoritativeWallet(payout, winnerSeat.OwnerSessionId);
            }

            winnerNames.Add(winnerSeat.PlayerName ?? $"Seat {winnerSeat.SeatIndex + 1}");
        }

        string handName = result.WinningHand.DisplayName;
        string statusMessage;
        string chatMessage;

        if (winnerCount == 1)
        {
            statusMessage = result.TotalPot > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk ({2})", winnerNames[0], result.TotalPot, handName)
                : $"{winnerNames[0]} won ({handName})";

            chatMessage = result.TotalPot > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0} won {1:N0} mk at {2} with {3}!", winnerNames[0], result.TotalPot, GetTableDisplayName(), handName)
                : $"{winnerNames[0]} won at {GetTableDisplayName()} with {handName}!";
        }
        else
        {
            string joinedNames = string.Join(", ", winnerNames);
            statusMessage = result.TotalPot > 0
                ? string.Format(CultureInfo.InvariantCulture, "Tie! {0} split {1:N0} mk ({2})", joinedNames, result.TotalPot, handName)
                : $"Tie! {joinedNames} ({handName})";

            chatMessage = result.TotalPot > 0
                ? string.Format(CultureInfo.InvariantCulture, "Tie at {0}! {1} split {2:N0} mk ({3:N0} mk each) with {4}!", GetTableDisplayName(), joinedNames, result.TotalPot, baseShare, handName)
                : $"Tie at {GetTableDisplayName()}! {joinedNames} tied with {handName}!";
        }

        tableState.SetStatusMessage(statusMessage);
        SendTableChatMessage(chatMessage);
    }

    private void TryJoinTable(Character character)
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        tableState.SetIsCampaign(GameMain.GameSession?.Campaign != null);

#if SERVER
        if (GameMain.Server == null) { return; }

        Client? client = null;
        foreach (Client connected in GameMain.Server.ConnectedClients)
        {
            if (connected.Character == character)
            {
                client = connected;
                break;
            }
        }

        if (client == null) { return; }

        string playerName = character.Name is { Length: > 0 } charName ? charName : client.Name;
        bool seatsChanged = FreeDisconnectedSeats();
        PokerSeatState? assignedSeat = tableState.GetOrAssignSeat(client.SessionId, playerName, out bool newlyJoined);

        if (assignedSeat == null)
        {
            GameMain.Server.SendDirectChatMessage("table is full", client, ChatMessageType.Server);
            if (RefreshServerSeatWallets()) { seatsChanged = true; }
            if (seatsChanged)
            {
                SyncTableAndSeatsToClients();
            }
            else
            {
                SyncTableAndSeatsToClient(client);
            }
            return;
        }

        IsActive = true;

        int balance = GetClientWalletBalance(client);
        if (assignedSeat.WalletBalance != balance)
        {
            assignedSeat.WalletBalance = balance;
            seatsChanged = true;
        }

        if (RefreshServerSeatWallets())
        {
            seatsChanged = true;
        }

        if (newlyJoined)
        {
            SendTableChatMessage($"{playerName} joined {GetTableDisplayName()}");
            seatsChanged = true;
        }

        if (seatsChanged)
        {
            SyncTableAndSeatsToClients();
        }
        else
        {
            // Keep the re-selecting client's seat/host/table/community view in sync
            SyncTableAndSeatsToClient(client);
        }
#elif CLIENT
        if (character != Character.Controlled) { return; }

        string playerName = character.Name is { Length: > 0 } charName ? charName : "You";
        PokerSeatState? assignedSeat = tableState.GetOrAssignSeat(SingleplayerSessionId, playerName, out bool newlyJoined);
        if (assignedSeat == null)
        {
            SendSingleplayerChatMessage("table is full");
            return;
        }

        assignedSeat.WalletBalance = GetLocalWalletBalance();

        if (newlyJoined)
        {
            SendTableChatMessage($"{playerName} joined {GetTableDisplayName()}");
        }

        OnSingleplayerSeatJoined(assignedSeat.SeatIndex);
#endif
    }

    private int GetAuthoritativeBalance(byte? sessionId)
    {
#if SERVER
        if (sessionId is byte sid && FindConnectedClient(sid) is Client client)
        {
            return GetClientWalletBalance(client);
        }
        return 0;
#elif CLIENT
        return GetLocalWalletBalance();
#else
        return 0;
#endif
    }

    private bool TryDeductAuthoritativeWallet(int amount, byte? sessionId)
    {
#if SERVER
        if (sessionId is byte sid
            && FindConnectedClient(sid) is Client client
            && GameMain.GameSession?.Campaign is MultiPlayerCampaign mpCampaign)
        {
            return mpCampaign.GetWallet(client).TryDeduct(amount);
        }
        return false;
#elif CLIENT
        if (GameMain.NetworkMember == null
            && GameMain.GameSession?.Campaign?.Wallet is Wallet wallet)
        {
            return wallet.TryDeduct(amount);
        }
        return false;
#else
        return false;
#endif
    }

    private void GiveToAuthoritativeWallet(int amount, byte? sessionId)
    {
        if (amount <= 0) { return; }

#if SERVER
        if (sessionId is byte sid
            && FindConnectedClient(sid) is Client client
            && GameMain.GameSession?.Campaign is MultiPlayerCampaign mpCampaign)
        {
            mpCampaign.GetWallet(client).Give(amount);
        }
#elif CLIENT
        if (GameMain.NetworkMember == null
            && GameMain.GameSession?.Campaign?.Wallet is Wallet wallet)
        {
            wallet.Give(amount);
        }
#endif
    }

    private void SendTableChatMessage(string message)
    {
#if SERVER
        GameMain.Server?.SendChatMessage(message, ChatMessageType.Server);
#elif CLIENT
        SendSingleplayerChatMessage(message);
#endif
    }

#if CLIENT
    private static int GetLocalWalletBalance()
    {
        return GameMain.GameSession?.Campaign?.Wallet?.Balance ?? 0;
    }

    private static void SendSingleplayerChatMessage(string message)
    {
        if (GameMain.NetworkMember == null)
        {
            GameMain.GameSession?.CrewManager?.AddSinglePlayerChatMessage(
                string.Empty,
                message,
                ChatMessageType.Server,
                sender: null);
        }
    }
#endif

    private string GetTableDisplayName()
    {
        string? roomName = item.CurrentHull?.DisplayName?.ToString();
        return string.IsNullOrWhiteSpace(roomName)
            ? $"{item.Name} (#{item.ID})"
            : $"{item.Name} #{item.ID} ({roomName})";
    }

#if SERVER
    private static Client? FindConnectedClient(byte sessionId)
    {
        if (GameMain.Server == null) { return null; }

        foreach (Client client in GameMain.Server.ConnectedClients)
        {
            if (client.SessionId == sessionId)
            {
                return client;
            }
        }

        return null;
    }

    private static int GetClientWalletBalance(Client client)
    {
        if (GameMain.GameSession?.Campaign is MultiPlayerCampaign mpCampaign)
        {
            return mpCampaign.GetWallet(client).Balance;
        }

        return 0;
    }

    private bool RefreshServerSeatWallets()
    {
        if (GameMain.Server == null) { return false; }

        bool anyChanged = false;
        var connectedClients = GameMain.Server.ConnectedClients;

        foreach (PokerSeatState seat in tableState.Seats)
        {
            if (seat.OwnerSessionId is not byte ownerId) { continue; }

            foreach (Client client in connectedClients)
            {
                if (client.SessionId != ownerId) { continue; }

                int balance = GetClientWalletBalance(client);
                if (seat.WalletBalance != balance)
                {
                    seat.WalletBalance = balance;
                    anyChanged = true;
                }
                break;
            }
        }

        return anyChanged;
    }

    private bool HasAnyOccupiedSeat()
    {
        foreach (PokerSeatState seat in tableState.Seats)
        {
            if (seat.IsOccupied) { return true; }
        }
        return false;
    }

    private void SyncTableAndSeatsToClients()
    {
        if (GameMain.Server == null) { return; }

        foreach (Client client in GameMain.Server.ConnectedClients)
        {
            SyncTableAndSeatsToClient(client);
        }
    }

    private void SyncTableAndSeatsToClient(Client client)
    {
        bool isCampaign = GameMain.GameSession?.Campaign != null;
        tableState.SetIsCampaign(isCampaign);

        Plugin.GameNetwork.SendToClient(
            client,
            PokerNetHeader.TableStateUpdated,
            new TableStateUpdated(
                item.ID,
                tableState.Stage,
                tableState.IsGameStarted,
                tableState.Pot,
                tableState.CurrentBet,
                tableState.CurrentTurnSeatIndex ?? -1,
                isCampaign,
                tableState.StatusMessage));

        foreach (PokerSeatState seat in tableState.Seats)
        {
            bool isLocalPlayer = seat.IsOccupied && seat.OwnerSessionId == client.SessionId;
            bool isHost = seat.IsOccupied && tableState.HostSeatIndex == seat.SeatIndex;

            Plugin.GameNetwork.SendToClient(
                client,
                PokerNetHeader.SeatUpdated,
                new SeatUpdated(
                    item.ID,
                    seat.SeatIndex,
                    seat.PlayerName ?? string.Empty,
                    seat.IsOccupied,
                    isLocalPlayer,
                    isHost,
                    seat.DealtCardCount,
                    seat.WalletBalance,
                    seat.CurrentBet,
                    seat.HasFolded,
                    seat.IsInCurrentHand));
        }

        // Sync any already-dealt community cards (for mid-hand joins/re-selects)
        var community = tableState.CommunityCards;
        for (int i = 0; i < community.Count; i++)
        {
            if (community[i].Card is Card communityCard)
            {
                Plugin.GameNetwork.SendToClient(
                    client,
                    PokerNetHeader.CommunityCardDealt,
                    new CommunityCardDealt(item.ID, i, communityCard.Rank, communityCard.Suit, IsNewlyDealt: false));
            }
        }

        // If the table is currently at Showdown, ensure revealed hands stay visible on re-select
        if (tableState.Stage == PokerStage.Showdown)
        {
            foreach (PokerSeatState seat in tableState.Seats)
            {
                if (!seat.IsActiveInHand) { continue; }
                var slots = seat.CardSlots;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i].Card is Card holeCard)
                    {
                        Plugin.GameNetwork.SendToClient(
                            client,
                            PokerNetHeader.ShowdownCardRevealed,
                            new ShowdownCardRevealed(item.ID, seat.SeatIndex, i, holeCard.Rank, holeCard.Suit, IsNewlyRevealed: false));
                    }
                }
            }
        }
    }

    private bool FreeDisconnectedSeats()
    {
        if (GameMain.Server == null) { return false; }

        bool anyFreed = false;
        var connectedClients = GameMain.Server.ConnectedClients;
        foreach (var seat in tableState.Seats)
        {
            if (seat.OwnerSessionId is not byte ownerId) { continue; }

            bool stillConnected = false;
            foreach (var client in connectedClients)
            {
                if (client.SessionId == ownerId)
                {
                    stillConnected = true;
                    break;
                }
            }

            if (!stillConnected)
            {
                tableState.ClearSeat(seat.SeatIndex);
                anyFreed = true;
            }
        }

        return anyFreed;
    }
#endif

    partial void InitProjectSpecific(ContentXElement element);
    partial void OnSingleplayerSeatJoined(int seatIndex);
    partial void OnSingleplayerSeatLeft();
}
