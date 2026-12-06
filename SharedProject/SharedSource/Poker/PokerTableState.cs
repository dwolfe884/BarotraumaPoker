namespace PokerMod.Poker;

public readonly record struct ShowdownResult(
    IReadOnlyList<int> WinnerSeatIndices,
    EvaluatedHand WinningHand,
    int TotalPot);

public sealed class PokerTableState
{
    public const int MaxSeats = 5;
    public const int DefaultSeatIndex = 0;
    public const int HandSize = 2;
    public const int CommunityCardCount = 5;
    public const int NonCampaignMinBet = 1;
    public const int NonCampaignMaxBet = 100;

    private readonly Deck deck = new();
    private readonly PokerSeatState[] seats;
    private readonly CardSlotState[] communityCards = new CardSlotState[CommunityCardCount];

    public IReadOnlyList<PokerSeatState> Seats => seats;
    public IReadOnlyList<CardSlotState> CommunityCards => communityCards;
    public int? HostSeatIndex { get; private set; }
    public PokerStage Stage { get; private set; } = PokerStage.Waiting;
    public bool IsGameStarted { get; private set; }
    public int Pot { get; private set; }
    public int CurrentBet { get; private set; }
    public int? CurrentTurnSeatIndex { get; private set; }
    public bool IsCampaign { get; private set; }
    public string StatusMessage { get; private set; } = string.Empty;

    public PokerTableState()
    {
        seats = new PokerSeatState[MaxSeats];
        for (int i = 0; i < MaxSeats; i++)
        {
            seats[i] = new PokerSeatState(i);
        }
    }

    public bool IsHost(byte sessionId)
    {
        return HostSeatIndex is int hostIndex
            && hostIndex >= 0
            && hostIndex < seats.Length
            && seats[hostIndex].OwnerSessionId == sessionId;
    }

    public bool IsPlayersTurn(byte sessionId)
    {
        return IsGameStarted
            && CurrentTurnSeatIndex is int turnIndex
            && turnIndex >= 0
            && turnIndex < seats.Length
            && seats[turnIndex].IsActiveInHand
            && seats[turnIndex].OwnerSessionId == sessionId;
    }

    public int GetCallAmount(int seatIndex)
    {
        if (seatIndex < 0 || seatIndex >= seats.Length) { return 0; }
        return Math.Max(0, CurrentBet - seats[seatIndex].CurrentBet);
    }

    public void SetHostSeat(int? seatIndex)
    {
        if (seatIndex is int idx && (idx < 0 || idx >= seats.Length))
        {
            HostSeatIndex = null;
            return;
        }

        HostSeatIndex = seatIndex;
    }

    public void SetIsCampaign(bool isCampaign)
    {
        IsCampaign = isCampaign;
    }

    public void SetStatusMessage(string message)
    {
        StatusMessage = message;
    }

    public void SetCommunityCard(int slotIndex, Card card)
    {
        if (slotIndex < 0 || slotIndex >= communityCards.Length) { return; }
        communityCards[slotIndex] = CardSlotState.FaceUp(card);
    }

    public void ClearCommunityCards()
    {
        for (int i = 0; i < communityCards.Length; i++)
        {
            communityCards[i] = CardSlotState.Empty;
        }
    }

    public void ApplySyncedState(
        PokerStage stage,
        bool isGameStarted,
        int pot,
        int currentBet,
        int? currentTurnSeatIndex,
        bool isCampaign,
        string statusMessage)
    {
        if (stage == PokerStage.PreFlop || stage == PokerStage.Waiting)
        {
            ClearCommunityCards();
        }

        Stage = stage;
        IsGameStarted = isGameStarted;
        Pot = Math.Max(0, pot);
        CurrentBet = Math.Max(0, currentBet);
        CurrentTurnSeatIndex = currentTurnSeatIndex is int idx && idx >= 0 && idx < seats.Length
            ? idx
            : null;
        IsCampaign = isCampaign;
        StatusMessage = statusMessage ?? string.Empty;
    }

    public PokerSeatState? GetOrAssignSeat(byte sessionId, string playerName, out bool newlyJoined)
    {
        foreach (var seat in seats)
        {
            if (seat.OwnerSessionId == sessionId)
            {
                seat.PlayerName = playerName;
                HostSeatIndex ??= seat.SeatIndex;
                newlyJoined = false;
                return seat;
            }
        }

        foreach (var seat in seats)
        {
            if (!seat.IsOccupied)
            {
                seat.OwnerSessionId = sessionId;
                seat.PlayerName = playerName;
                HostSeatIndex ??= seat.SeatIndex;
                newlyJoined = true;
                return seat;
            }
        }

        newlyJoined = false;
        return null;
    }

    public void ClearSeat(int seatIndex)
    {
        if (seatIndex < 0 || seatIndex >= seats.Length) { return; }

        seats[seatIndex].ClearSeat();

        if (HostSeatIndex == seatIndex)
        {
            HostSeatIndex = FindFirstOccupiedSeatIndex();
        }

        if (CurrentTurnSeatIndex == seatIndex)
        {
            CurrentTurnSeatIndex = FindNextActionableSeatIndex(seatIndex);
        }

        if (FindFirstOccupiedSeatIndex() == null || (IsGameStarted && CurrentTurnSeatIndex == null))
        {
            EndHand(PokerStage.Waiting);
        }
    }

    public void StartNewHand()
    {
        deck.ResetAndShuffle();
        ClearCommunityCards();
        Pot = 0;
        CurrentBet = 0;
        StatusMessage = string.Empty;

        foreach (var seat in seats)
        {
            if (seat.IsOccupied)
            {
                seat.SetHand(deck.Deal(HandSize));
            }
            else
            {
                seat.ClearHand();
            }
        }

        CurrentTurnSeatIndex = FindFirstActionableSeatFromHost();
        IsGameStarted = CurrentTurnSeatIndex.HasValue;
        Stage = IsGameStarted ? PokerStage.PreFlop : PokerStage.Waiting;
    }

    public void RecordPlayerBet(int seatIndex, PokerPlayerAction action, int amountAdded, bool isAllIn)
    {
        if (seatIndex < 0 || seatIndex >= seats.Length) { return; }

        PokerSeatState actingSeat = seats[seatIndex];

        if (amountAdded > 0)
        {
            actingSeat.CurrentBet += amountAdded;
            Pot += amountAdded;
            if (actingSeat.CurrentBet > CurrentBet)
            {
                CurrentBet = actingSeat.CurrentBet;
            }
        }

        if (isAllIn)
        {
            actingSeat.IsAllIn = true;
        }

        actingSeat.HasActedThisRound = true;

        if (action == PokerPlayerAction.Raise)
        {
            // Every other active player in the hand must respond to the new raise
            foreach (var seat in seats)
            {
                if (seat.SeatIndex != seatIndex && seat.IsActiveInHand && !seat.IsAllIn)
                {
                    seat.HasActedThisRound = false;
                }
            }
        }
    }

    public bool IsBettingRoundComplete()
    {
        int activeCount = 0;
        foreach (var seat in seats)
        {
            if (!seat.IsActiveInHand) { continue; }
            activeCount++;

            if (seat.IsAllIn) { continue; }
            if (!seat.HasActedThisRound || seat.CurrentBet < CurrentBet)
            {
                return false;
            }
        }

        return activeCount > 0;
    }

    public void AdvanceTurnFrom(int seatIndex)
    {
        CurrentTurnSeatIndex = FindNextActionableSeatIndex(seatIndex);
    }

    /// <summary>
    /// Advances to the next street (PreFlop -> Flop -> Turn -> River -> Showdown),
    /// dealing the corresponding community cards and resetting street bets.
    /// Returns the newly dealt community card slot indices and cards.
    /// </summary>
    public List<(int SlotIndex, Card Card)> AdvanceStage()
    {
        var newlyDealt = new List<(int SlotIndex, Card Card)>();

        switch (Stage)
        {
            case PokerStage.PreFlop:
                Stage = PokerStage.Flop;
                DealCommunityCards(startIndex: 0, count: 3, newlyDealt);
                break;

            case PokerStage.Flop:
                Stage = PokerStage.Turn;
                DealCommunityCards(startIndex: 3, count: 1, newlyDealt);
                break;

            case PokerStage.Turn:
                Stage = PokerStage.River;
                DealCommunityCards(startIndex: 4, count: 1, newlyDealt);
                break;

            case PokerStage.River:
                Stage = PokerStage.Showdown;
                IsGameStarted = false;
                CurrentTurnSeatIndex = null;
                return newlyDealt;

            default:
                return newlyDealt;
        }

        CurrentBet = 0;
        foreach (var seat in seats)
        {
            if (seat.IsActiveInHand)
            {
                seat.ResetForNextStreet();
            }
        }

        CurrentTurnSeatIndex = FindFirstActionableSeatFromHost();
        return newlyDealt;
    }

    /// <summary>
    /// Returns true if fewer than 2 non-all-in active players can still bet on remaining streets
    /// (unless solo-testing with only 1 total active player).
    /// </summary>
    public bool ShouldRunOutBoardToShowdown()
    {
        int activeCount = 0;
        int canBetCount = 0;
        foreach (var seat in seats)
        {
            if (!seat.IsActiveInHand) { continue; }
            activeCount++;
            if (!seat.IsAllIn) { canBetCount++; }
        }

        // In multi-player hands, if 0 or 1 players can still bet (everyone else is all-in), run out remaining streets
        return activeCount > 1 && canBetCount <= 1;
    }

    public ShowdownResult EvaluateShowdown()
    {
        var board = new List<Card>(CommunityCardCount);
        foreach (var slot in communityCards)
        {
            if (slot.Card is Card c) { board.Add(c); }
        }

        var winners = new List<int>();
        EvaluatedHand bestHand = default;
        bool hasBest = false;

        int startSeat = HostSeatIndex ?? 0;
        for (int offset = 0; offset < seats.Length; offset++)
        {
            int idx = (startSeat + offset) % seats.Length;
            PokerSeatState seat = seats[idx];
            if (!seat.IsActiveInHand) { continue; }

            var sevenCards = new List<Card>(HandSize + board.Count);
            foreach (var holeSlot in seat.CardSlots)
            {
                if (holeSlot.Card is Card holeCard) { sevenCards.Add(holeCard); }
            }
            sevenCards.AddRange(board);

            EvaluatedHand evaluated = PokerHandEvaluator.EvaluateBestHand(sevenCards);
            if (!hasBest || evaluated.CompareTo(bestHand) > 0)
            {
                bestHand = evaluated;
                hasBest = true;
                winners.Clear();
                winners.Add(seat.SeatIndex);
            }
            else if (evaluated.CompareTo(bestHand) == 0)
            {
                winners.Add(seat.SeatIndex);
            }
        }

        int totalPot = Pot;
        Stage = PokerStage.Showdown;
        IsGameStarted = false;
        CurrentTurnSeatIndex = null;
        CurrentBet = 0;
        Pot = 0;

        return new ShowdownResult(winners, bestHand, totalPot);
    }

    /// <summary>
    /// Folds the specified seat and advances the turn.
    /// Returns the winning seat index and pot if everyone else folded and a single active player remains.
    /// </summary>
    public (bool HandEnded, int? WinnerSeatIndex, int AwardedPot) FoldSeatAndAdvanceTurn(int seatIndex)
    {
        if (seatIndex < 0 || seatIndex >= seats.Length)
        {
            return (false, null, 0);
        }

        seats[seatIndex].Fold();

        int activeCount = 0;
        int? lastActiveSeat = null;
        foreach (var seat in seats)
        {
            if (seat.IsActiveInHand)
            {
                activeCount++;
                lastActiveSeat = seat.SeatIndex;
            }
        }

        if (activeCount == 0)
        {
            EndHand(PokerStage.Waiting);
            return (true, null, 0);
        }

        if (activeCount == 1)
        {
            int wonPot = Pot;
            EndHand(PokerStage.Waiting);
            return (true, lastActiveSeat, wonPot);
        }

        CurrentTurnSeatIndex = FindNextActionableSeatIndex(seatIndex);
        return (false, null, 0);
    }

    public void EndHand(PokerStage endingStage)
    {
        if (endingStage == PokerStage.Waiting)
        {
            ClearCommunityCards();
        }
        Stage = endingStage;
        IsGameStarted = false;
        Pot = 0;
        CurrentBet = 0;
        CurrentTurnSeatIndex = null;
    }

    private void DealCommunityCards(int startIndex, int count, List<(int SlotIndex, Card Card)> output)
    {
        for (int i = 0; i < count; i++)
        {
            int slotIndex = startIndex + i;
            if (slotIndex >= communityCards.Length) { break; }
            Card card = deck.DealOne();
            communityCards[slotIndex] = CardSlotState.FaceUp(card);
            output.Add((slotIndex, card));
        }
    }

    private int? FindFirstOccupiedSeatIndex()
    {
        foreach (var seat in seats)
        {
            if (seat.IsOccupied)
            {
                return seat.SeatIndex;
            }
        }

        return null;
    }

    private int? FindFirstActionableSeatFromHost()
    {
        int start = HostSeatIndex ?? 0;
        for (int offset = 0; offset < seats.Length; offset++)
        {
            int candidate = (start + offset) % seats.Length;
            if (seats[candidate].IsActiveInHand && !seats[candidate].IsAllIn)
            {
                return candidate;
            }
        }

        return null;
    }

    private int? FindNextActionableSeatIndex(int fromSeatIndex)
    {
        for (int offset = 1; offset <= seats.Length; offset++)
        {
            int candidate = (fromSeatIndex + offset) % seats.Length;
            if (seats[candidate].IsActiveInHand && !seats[candidate].IsAllIn)
            {
                return candidate;
            }
        }

        return null;
    }
}
