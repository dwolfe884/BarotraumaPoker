using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using PokerMod.Audio;
using PokerMod.Poker;
using PokerMod.UI;

namespace PokerMod;

public partial class PokerTable
{
    private const float TableAspectRatio = 960f / 516f;
    private const float CommunityCardStaggerSeconds = 0.11f;
    private const float SeatDealStaggerSeconds = 0.05f;
    private const float HoleCardStaggerSeconds = 0.12f;

    private static readonly Color TableTitleColor = new(226, 214, 182, 235);
    private static readonly Color PotColor = new(235, 200, 95);
    private static readonly Color ActiveTurnTextColor = new(115, 240, 140);
    private static readonly Color WaitingTextColor = new(195, 200, 205, 215);
    private static readonly Color ControlsPanelBgColor = new(18, 22, 26, 230);
    private static readonly Color ControlsPanelBorderColor = new(145, 138, 120, 190);

    private PokerCardSprites? cardSprites;
    private PokerTableSounds? tableSounds;
    private readonly List<PokerSeatView> seatViews = new(PokerTableState.MaxSeats);
    private readonly List<PokerCardView> communityCardViews = new(PokerTableState.CommunityCardCount);

    private GUITextBlock? potLabel;
    private GUITextBlock? turnLabel;
    private GUIButton? startHandButton;
    private GUIButton? newHandButton;
    private GUITextBlock? controlsHintLabel;
    private GUIFrame? actionButtonsRow;
    private GUIFrame? sliderRowContainer;
    private GUIButton? checkButton;
    private GUIButton? callButton;
    private GUIButton? raiseButton;
    private GUIButton? foldButton;
    private GUIButton? leaveTableButton;
    private GUIButton? idleLeaveButton;
    private GUIScrollBar? betSlider;
    private GUITextBlock? betAmountLabel;

    private string? lastLocalPlayerName;
    private int lastLocalWalletBalance = -1;
    private int? localServerSeatIndex;
    private int selectedRaiseAmount = PokerTableState.NonCampaignMinBet;
    private bool hasSyncedInitialState;
    private bool lastTableSyncHadActiveHand;
    private double suppressRevealSoundsUntilTime;

    private bool IsLocalPlayerHost =>
        localServerSeatIndex.HasValue && localServerSeatIndex == tableState.HostSeatIndex;

    private bool IsLocalPlayersTurn =>
        tableState.IsGameStarted
        && localServerSeatIndex is int localIdx
        && localIdx == tableState.CurrentTurnSeatIndex
        && tableState.Seats[localIdx].IsActiveInHand;

    private bool IsLocalPlayerWaitingNextHand =>
        tableState.IsGameStarted
        && localServerSeatIndex is int localIdx
        && !tableState.Seats[localIdx].IsInCurrentHand;

    public override bool RecreateGUIOnResolutionChange => true;

    partial void InitProjectSpecific(ContentXElement element)
    {
        cardSprites = new PokerCardSprites(element);
        tableSounds = new PokerTableSounds(element);
        CreateGUI();
    }

    partial void OnSingleplayerSeatJoined(int seatIndex)
    {
        localServerSeatIndex = seatIndex;
        RefreshTableDisplay(animateCards: false);
    }

    partial void OnSingleplayerSeatLeft()
    {
        localServerSeatIndex = null;
        tableState.ClearCommunityCards();
        RefreshTableDisplay(animateCards: false);
    }

    // Create the custom GUI for the poker table, playing cards, seats, and actions menu
    protected override void CreateGUI()
    {
        if (GuiFrame == null || cardSprites == null) { return; }

        seatViews.Clear();
        communityCardViews.Clear();

        // Hide the default rectangular ItemUI box so the simulated poker table + dedicated bottom bar are the UI
        GuiFrame.Color = Color.Transparent;
        GuiFrame.HoverColor = Color.Transparent;
        GuiFrame.SelectedColor = Color.Transparent;
        GuiFrame.PressedColor = Color.Transparent;
        GuiFrame.OutlineColor = Color.Transparent;

        // Top 80% of GuiFrame: Simulated Poker Table Overlay
        var tableZone = new GUIFrame(
            new RectTransform(new Vector2(1.0f, 0.80f), GuiFrame.RectTransform, Anchor.TopCenter),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false
        };

        // Lock tableRoot to the exact aspect ratio of table_ui.png inside tableZone
        float zoneAspect = tableZone.Rect.Height > 0
            ? (float)tableZone.Rect.Width / tableZone.Rect.Height
            : TableAspectRatio;
        Vector2 tableRelativeSize = zoneAspect >= TableAspectRatio
            ? new Vector2(TableAspectRatio / zoneAspect, 1.0f)
            : new Vector2(1.0f, zoneAspect / TableAspectRatio);

        var tableRoot = new GUIFrame(
            new RectTransform(tableRelativeSize, tableZone.RectTransform, Anchor.Center),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false
        };

        if (cardSprites.TableBackground != null)
        {
            new GUIImage(
                new RectTransform(Vector2.One, tableRoot.RectTransform, Anchor.Center),
                cardSprites.TableBackground,
                scaleToFit: true)
            {
                CanBeFocused = false
            };
        }

        // Top-rail New Hand button for the host once a game has started
        newHandButton = new GUIButton(
            new RectTransform(new Vector2(0.16f, 0.085f), tableRoot.RectTransform, Anchor.TopCenter)
            {
                RelativeOffset = new Vector2(0f, 0.035f)
            },
            text: "New Hand")
        {
            Visible = false,
            OnClicked = (_, _) =>
            {
                OnStartHandButtonClicked();
                return true;
            }
        };

        // Stage & Pot header above the community cards
        potLabel = new GUITextBlock(
            new RectTransform(new Vector2(0.46f, 0.08f), tableRoot.RectTransform, Anchor.TopCenter)
            {
                RelativeOffset = new Vector2(0f, 0.19f)
            },
            "POKER TABLE",
            textColor: TableTitleColor,
            font: GUIStyle.SubHeadingFont,
            textAlignment: Alignment.Center,
            style: null)
        {
            CanBeFocused = false,
            Padding = Vector4.Zero,
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };

        // 5 community card slots centered in the middle of the table (Flop 1-3, Turn 4, River 5)
        var communityRow = new GUILayoutGroup(
            new RectTransform(new Vector2(0.48f, 0.22f), tableRoot.RectTransform, Anchor.Center)
            {
                RelativeOffset = new Vector2(0f, -0.06f)
            },
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            RelativeSpacing = 0.015f
        };

        for (int i = 0; i < PokerTableState.CommunityCardCount; i++)
        {
            var slotContainer = new GUIFrame(
                new RectTransform(new Vector2(0.188f, 1.0f), communityRow.RectTransform),
                style: null,
                color: Color.Transparent)
            {
                CanBeFocused = false
            };

            communityCardViews.Add(new PokerCardView(slotContainer.RectTransform, cardSprites));
        }

        // Turn / Showdown status banner directly below the community cards
        turnLabel = new GUITextBlock(
            new RectTransform(new Vector2(0.48f, 0.07f), tableRoot.RectTransform, Anchor.TopCenter)
            {
                RelativeOffset = new Vector2(0f, 0.56f)
            },
            string.Empty,
            textColor: WaitingTextColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.Center,
            style: null)
        {
            CanBeFocused = false,
            Padding = Vector4.Zero,
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };

        // 5 seats around the table:
        // UI Slot 0: Current player (Bottom-Center)
        seatViews.Add(new PokerSeatView(
            tableRoot.RectTransform,
            relativeSize: new Vector2(0.26f, 0.34f),
            anchor: Anchor.BottomCenter,
            relativeOffset: new Vector2(0f, 0.02f),
            sprites: cardSprites,
            isLocalSeat: true));

        // UI Slot 1: Left-Bottom opponent
        seatViews.Add(new PokerSeatView(
            tableRoot.RectTransform,
            relativeSize: new Vector2(0.19f, 0.27f),
            anchor: Anchor.BottomLeft,
            relativeOffset: new Vector2(0.05f, 0.13f),
            sprites: cardSprites,
            isLocalSeat: false));

        // UI Slot 2: Left-Top opponent
        seatViews.Add(new PokerSeatView(
            tableRoot.RectTransform,
            relativeSize: new Vector2(0.19f, 0.27f),
            anchor: Anchor.TopLeft,
            relativeOffset: new Vector2(0.05f, 0.13f),
            sprites: cardSprites,
            isLocalSeat: false));

        // UI Slot 3: Right-Top opponent
        seatViews.Add(new PokerSeatView(
            tableRoot.RectTransform,
            relativeSize: new Vector2(0.19f, 0.27f),
            anchor: Anchor.TopRight,
            relativeOffset: new Vector2(0.05f, 0.13f),
            sprites: cardSprites,
            isLocalSeat: false));

        // UI Slot 4: Right-Bottom opponent
        seatViews.Add(new PokerSeatView(
            tableRoot.RectTransform,
            relativeSize: new Vector2(0.19f, 0.27f),
            anchor: Anchor.BottomRight,
            relativeOffset: new Vector2(0.05f, 0.13f),
            sprites: cardSprites,
            isLocalSeat: false));

        // Bottom 18% of GuiFrame: Dedicated Player Controls Bar below the table overlay
        BuildControlsBar(GuiFrame.RectTransform);

        RefreshTableDisplay(animateCards: false);
    }

    // Create GUI component for controls at the bottom of the poker table overlay
    private void BuildControlsBar(RectTransform parent)
    {
        var controlsBar = new GUIFrame(
            new RectTransform(new Vector2(0.86f, 0.18f), parent, Anchor.BottomCenter),
            style: null,
            color: ControlsPanelBgColor)
        {
            CanBeFocused = false,
            OutlineColor = ControlsPanelBorderColor
        };

        var inner = new GUIFrame(
            new RectTransform(new Vector2(0.96f, 0.86f), controlsBar.RectTransform, Anchor.Center),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false
        };

        // Pre-game / idle controls: centered Deal (host only) + Leave Table (any seated player) + status hint
        controlsHintLabel = new GUITextBlock(
            new RectTransform(new Vector2(0.50f, 0.55f), inner.RectTransform, Anchor.CenterLeft),
            string.Empty,
            textColor: WaitingTextColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.CenterLeft,
            style: null)
        {
            CanBeFocused = false,
            Padding = new Vector4(8f, 0f, 8f, 0f),
            AutoScaleHorizontal = true,
            AutoScaleVertical = true,
            Visible = false
        };

        startHandButton = new GUIButton(
            new RectTransform(new Vector2(0.24f, 0.56f), inner.RectTransform, Anchor.Center),
            text: "Deal")
        {
            Visible = false,
            OnClicked = (_, _) =>
            {
                OnStartHandButtonClicked();
                return true;
            }
        };

        idleLeaveButton = new GUIButton(
            new RectTransform(new Vector2(0.20f, 0.56f), inner.RectTransform, Anchor.CenterRight),
            text: "Leave Table")
        {
            Visible = false,
            OnClicked = (_, _) =>
            {
                OnLeaveTableButtonClicked();
                return true;
            }
        };

        // Active-turn controls: 2-row panel (Row 1: Check/Call/Raise/Fold/Leave Table, Row 2: Bet Slider + mk)
        var turnLayout = new GUILayoutGroup(
            new RectTransform(Vector2.One, inner.RectTransform, Anchor.Center),
            isHorizontal: false,
            childAnchor: Anchor.TopCenter)
        {
            RelativeSpacing = 0.08f
        };

        actionButtonsRow = new GUIFrame(
            new RectTransform(new Vector2(1.0f, 0.50f), turnLayout.RectTransform),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false,
            Visible = false
        };

        var buttonsLayout = new GUILayoutGroup(
            new RectTransform(Vector2.One, actionButtonsRow.RectTransform, Anchor.Center),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            RelativeSpacing = 0.015f
        };

        checkButton = new GUIButton(
            new RectTransform(new Vector2(0.188f, 1.0f), buttonsLayout.RectTransform),
            text: "Check")
        {
            OnClicked = (_, _) =>
            {
                OnPlayerActionButtonClicked(PokerPlayerAction.Check);
                return true;
            }
        };

        callButton = new GUIButton(
            new RectTransform(new Vector2(0.188f, 1.0f), buttonsLayout.RectTransform),
            text: "Call")
        {
            OnClicked = (_, _) =>
            {
                OnPlayerActionButtonClicked(PokerPlayerAction.Call);
                return true;
            }
        };

        raiseButton = new GUIButton(
            new RectTransform(new Vector2(0.188f, 1.0f), buttonsLayout.RectTransform),
            text: "Raise")
        {
            OnClicked = (_, _) =>
            {
                OnPlayerActionButtonClicked(PokerPlayerAction.Raise);
                return true;
            }
        };

        foldButton = new GUIButton(
            new RectTransform(new Vector2(0.188f, 1.0f), buttonsLayout.RectTransform),
            text: "Fold")
        {
            OnClicked = (_, _) =>
            {
                OnPlayerActionButtonClicked(PokerPlayerAction.Fold);
                return true;
            }
        };

        leaveTableButton = new GUIButton(
            new RectTransform(new Vector2(0.188f, 1.0f), buttonsLayout.RectTransform),
            text: "Leave Table")
        {
            OnClicked = (_, _) =>
            {
                OnLeaveTableButtonClicked();
                return true;
            }
        };

        sliderRowContainer = new GUIFrame(
            new RectTransform(new Vector2(1.0f, 0.42f), turnLayout.RectTransform),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false,
            Visible = false
        };

        var sliderLayout = new GUILayoutGroup(
            new RectTransform(Vector2.One, sliderRowContainer.RectTransform, Anchor.Center),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            RelativeSpacing = 0.02f
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.14f, 1.0f), sliderLayout.RectTransform),
            "Raise:",
            textColor: TableTitleColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.CenterLeft,
            style: null)
        {
            CanBeFocused = false,
            Padding = Vector4.Zero,
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };

        betSlider = new GUIScrollBar(
            new RectTransform(new Vector2(0.66f, 0.85f), sliderLayout.RectTransform),
            barSize: 0.12f,
            style: "GUISlider",
            isHorizontal: true)
        {
            Range = new Vector2(PokerTableState.NonCampaignMinBet, PokerTableState.NonCampaignMaxBet),
            OnMoved = (scrollBar, _) =>
            {
                selectedRaiseAmount = (int)Math.Round(scrollBar.BarScrollValue);
                if (betAmountLabel != null)
                {
                    betAmountLabel.Text = FormatCurrency(selectedRaiseAmount);
                }
                return true;
            }
        };

        betAmountLabel = new GUITextBlock(
            new RectTransform(new Vector2(0.16f, 1.0f), sliderLayout.RectTransform),
            FormatCurrency(selectedRaiseAmount),
            textColor: PotColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.CenterRight,
            style: null)
        {
            CanBeFocused = false,
            Padding = Vector4.Zero,
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };
    }

    // ItemComponent hook that is run every frame the UI is open
    public override void UpdateHUDComponentSpecific(Character character, float deltaTime, Camera cam)
    {
        // Handle card animations if any need to happen
        UpdateCardAnimations();

        // Get our players name+balance
        string currentName = character?.Name is { Length: > 0 } name ? name : "You";
        int currentBalance = GetLocalWalletBalance();

        bool needsRefresh = currentName != lastLocalPlayerName || currentBalance != lastLocalWalletBalance;
        if (!needsRefresh) { return; }

        lastLocalPlayerName = currentName;
        lastLocalWalletBalance = currentBalance;

        // In singleplayer, keep the seated local player's state balance in sync with the campaign wallet
        if (GameMain.NetworkMember == null && localServerSeatIndex is int localIdx)
        {
            tableState.Seats[localIdx].WalletBalance = currentBalance;
        }

        RefreshTableDisplay(currentName, animateCards: false);
    }

    // Called in single player when the host clicks start game
    private void OnStartHandButtonClicked()
    {
        if (!IsLocalPlayerHost || tableState.IsGameStarted) { return; }

        if (GameMain.NetworkMember is { IsClient: true })
        {
            Plugin.GameNetwork.Send(
                PokerNetHeader.StartHand,
                new StartHandRequest(item.ID));
            return;
        }

        // Singleplayer: host has authority over the deck and game state
        StartNewHand();
        if (tableState.IsGameStarted)
        {
            tableSounds?.PlayDeal(item);
        }
        RefreshTableDisplay();
        if (tableState.IsGameStarted)
        {
            RestartAllSeatCardFadeIns();
        }
    }

    private void OnPlayerActionButtonClicked(PokerPlayerAction action)
    {
        if (!IsLocalPlayersTurn) { return; }

        int amount = action == PokerPlayerAction.Raise ? selectedRaiseAmount : 0;

        if (GameMain.NetworkMember is { IsClient: true })
        {
            Plugin.GameNetwork.Send(
                PokerNetHeader.PlayerAction,
                new PlayerActionRequest(item.ID, action, amount));
            return;
        }

        // Singleplayer: process player action locally and refresh
        PokerStage previousStage = tableState.Stage;
        ProcessPlayerAction(action, amount);
        if (action == PokerPlayerAction.Fold)
        {
            tableSounds?.PlayFold(item);
        }
        if (tableState.Stage != previousStage
            && tableState.Stage is PokerStage.Flop or PokerStage.Turn or PokerStage.River or PokerStage.Showdown)
        {
            tableSounds?.PlayReveal(item);
        }
        RefreshTableDisplay();
    }

    private void OnLeaveTableButtonClicked()
    {
        if (localServerSeatIndex is not int localIdx) { return; }
        bool inActiveHand = tableState.IsGameStarted && tableState.Seats[localIdx].IsInCurrentHand;
        if (inActiveHand && !IsLocalPlayersTurn) { return; }

        if (GameMain.NetworkMember is { IsClient: true })
        {
            Plugin.GameNetwork.Send(
                PokerNetHeader.LeaveTable,
                new LeaveTableRequest(item.ID));
            return;
        }

        // Singleplayer: fold (if active) and unassign seat locally
        if (inActiveHand)
        {
            tableSounds?.PlayFold(item);
        }
        LeaveTable();
    }

    internal void ApplyTableStateUpdate(TableStateUpdated data)
    {
        bool isFirstSync = !hasSyncedInitialState;
        PokerStage previousStage = tableState.Stage;
        bool wasGameStarted = tableState.IsGameStarted;

        hasSyncedInitialState = true;
        lastTableSyncHadActiveHand = wasGameStarted || data.IsGameStarted;

        if (isFirstSync
            && data.Stage is PokerStage.Flop or PokerStage.Turn or PokerStage.River or PokerStage.Showdown)
        {
            // Suppress catch-up community/showdown card reveal sounds when first syncing an in-progress hand
            suppressRevealSoundsUntilTime = Timing.TotalTime + 0.5;
        }

        int? turnSeat = data.CurrentTurnSeatIndex >= 0 ? data.CurrentTurnSeatIndex : null;
        tableState.ApplySyncedState(
            data.Stage,
            data.IsGameStarted,
            data.Pot,
            data.CurrentBet,
            turnSeat,
            data.IsCampaign,
            data.StatusMessage);

        if (!isFirstSync
            && previousStage != PokerStage.Showdown
            && data.Stage == PokerStage.Showdown)
        {
            tableSounds?.PlayReveal(item);
        }

        RefreshTableDisplay(animateCards: false);
    }

    internal void ApplySeatUpdate(SeatUpdated data)
    {
        if (data.SeatIndex < 0 || data.SeatIndex >= tableState.Seats.Count) { return; }

        PokerSeatState seat = tableState.Seats[data.SeatIndex];
        bool wasActiveInHand = seat.IsActiveInHand;

        if (!data.IsOccupied)
        {
            seat.ClearSeat();
            if (localServerSeatIndex == data.SeatIndex)
            {
                localServerSeatIndex = null;
            }
            if (tableState.HostSeatIndex == data.SeatIndex)
            {
                tableState.SetHostSeat(null);
            }
        }
        else
        {
            seat.PlayerName = data.PlayerName;
            seat.WalletBalance = data.WalletBalance;
            seat.CurrentBet = data.CurrentBet;
            seat.HasFolded = data.HasFolded;
            seat.IsInCurrentHand = data.IsInCurrentHand;

            if (data.HasFolded || !data.IsInCurrentHand)
            {
                seat.ClearCards();
            }
            else if (data.IsLocalPlayer)
            {
                if (data.CardCount == 0)
                {
                    seat.ClearCards();
                }
            }
            else if (tableState.Stage != PokerStage.Showdown)
            {
                // During active play, opponent cards stay face-down; at Showdown keep revealed face-up cards
                seat.SetHiddenCardCount(data.CardCount);
            }
            else if (data.CardCount == 0)
            {
                seat.ClearCards();
            }

            if (data.IsLocalPlayer)
            {
                localServerSeatIndex = data.SeatIndex;
            }

            if (data.IsHost)
            {
                tableState.SetHostSeat(data.SeatIndex);
            }
            else if (tableState.HostSeatIndex == data.SeatIndex)
            {
                tableState.SetHostSeat(null);
            }
        }

        if (hasSyncedInitialState && wasActiveInHand)
        {
            bool folded = data.IsOccupied && data.HasFolded;
            bool leftMidHand = !data.IsOccupied && lastTableSyncHadActiveHand;
            if (folded || leftMidHand)
            {
                tableSounds?.PlayFold(item);
            }
        }

        RefreshTableDisplay(animateCards: false);
    }

    internal void ApplyDealtCard(int serverSeatIndex, string playerName, int cardSlotIndex, Card card)
    {
        if (serverSeatIndex < 0 || serverSeatIndex >= tableState.Seats.Count) { return; }

        localServerSeatIndex = serverSeatIndex;
        PokerSeatState seat = tableState.Seats[serverSeatIndex];
        seat.PlayerName = playerName;
        seat.SetCard(cardSlotIndex, card);
        tableSounds?.PlayDeal(item);
        RefreshTableDisplay(animateCards: false);
        RestartSeatCardFadeIn(serverSeatIndex, cardSlotIndex);
    }

    internal void ApplyHiddenDealtCard(int serverSeatIndex, string playerName, int cardSlotIndex)
    {
        if (serverSeatIndex < 0 || serverSeatIndex >= tableState.Seats.Count) { return; }

        PokerSeatState seat = tableState.Seats[serverSeatIndex];
        seat.PlayerName = playerName;
        seat.SetHiddenCard(cardSlotIndex);
        tableSounds?.PlayDeal(item);
        RefreshTableDisplay(animateCards: false);
        RestartSeatCardFadeIn(serverSeatIndex, cardSlotIndex);
    }

    internal void ApplyCommunityCard(int communitySlotIndex, Card card, bool isNewlyDealt)
    {
        bool wasEmpty = communitySlotIndex >= 0
            && communitySlotIndex < tableState.CommunityCards.Count
            && !tableState.CommunityCards[communitySlotIndex].HasCard;

        tableState.SetCommunityCard(communitySlotIndex, card);

        bool shouldAnimateAndPlay = isNewlyDealt && wasEmpty && Timing.TotalTime >= suppressRevealSoundsUntilTime;
        if (shouldAnimateAndPlay)
        {
            tableSounds?.PlayReveal(item);
        }

        RefreshTableDisplay(animateCards: shouldAnimateAndPlay);
    }

    internal void ApplyShowdownCardReveal(int serverSeatIndex, int cardSlotIndex, Card card, bool isNewlyRevealed)
    {
        if (serverSeatIndex < 0 || serverSeatIndex >= tableState.Seats.Count) { return; }

        PokerSeatState seat = tableState.Seats[serverSeatIndex];
        bool wasHidden = cardSlotIndex >= 0
            && cardSlotIndex < seat.CardSlots.Count
            && seat.CardSlots[cardSlotIndex].IsFaceDown;

        seat.RevealCard(cardSlotIndex, card);

        bool shouldAnimateAndPlay = isNewlyRevealed && wasHidden && Timing.TotalTime >= suppressRevealSoundsUntilTime;
        if (shouldAnimateAndPlay)
        {
            tableSounds?.PlayReveal(item);
        }

        RefreshTableDisplay(animateCards: shouldAnimateAndPlay);
    }

    // Update UI for table with current players, wallets, card states, seats, etc
    private void RefreshTableDisplay(string? localPlayerNameOverride = null, bool animateCards = true)
    {
        if (seatViews.Count == 0) { return; }

        if (GameMain.NetworkMember == null)
        {
            tableState.SetIsCampaign(GameMain.GameSession?.Campaign != null);
        }

        string localPlayerName = localPlayerNameOverride
            ?? (Character.Controlled?.Name is { Length: > 0 } name ? name : "You");
        lastLocalPlayerName = localPlayerName;
        lastLocalWalletBalance = GetLocalWalletBalance();

        RefreshCommunityCards(animateCards);
        RefreshCenterControls();

        var seats = tableState.Seats;

        if (localServerSeatIndex is int localIdx)
        {
            for (int uiIndex = 0; uiIndex < seatViews.Count; uiIndex++)
            {
                int mappedSeatIndex = (localIdx + uiIndex) % PokerTableState.MaxSeats;
                PokerSeatState mappedSeat = seats[mappedSeatIndex];
                bool occupied = mappedSeat.IsOccupied;
                bool isHost = occupied && tableState.HostSeatIndex == mappedSeatIndex;
                bool isTurn = tableState.IsGameStarted && mappedSeat.IsActiveInHand && tableState.CurrentTurnSeatIndex == mappedSeatIndex;
                bool isWaiting = tableState.IsGameStarted && occupied && !mappedSeat.IsInCurrentHand;
                string? nameOverride = uiIndex == 0 ? localPlayerName : null;
                int? balanceOverride = uiIndex == 0 && GameMain.NetworkMember == null ? lastLocalWalletBalance : null;
                seatViews[uiIndex].UpdateFromState(mappedSeat, uiIndex + 1, isHost, isTurn, isWaiting, nameOverride, balanceOverride, animateCards, uiIndex * SeatDealStaggerSeconds);
            }
            return;
        }

        // Not currently seated (spectating or just left the table):
        // show empty local slot at bottom-center and seated players in the side slots.
        seatViews[0].UpdateFromState(null, 1, isHost: false, isCurrentTurn: false, isWaitingNextHand: false, displayNameOverride: $"{localPlayerName} (Unseated)", balanceOverride: lastLocalWalletBalance, animateCards: animateCards);

        int nextSideSlot = 1;
        for (int i = 0; i < seats.Count && nextSideSlot < seatViews.Count; i++)
        {
            if (seats[i].IsOccupied)
            {
                bool isHost = tableState.HostSeatIndex == i;
                bool isTurn = tableState.IsGameStarted && seats[i].IsActiveInHand && tableState.CurrentTurnSeatIndex == i;
                bool isWaiting = tableState.IsGameStarted && !seats[i].IsInCurrentHand;
                seatViews[nextSideSlot].UpdateFromState(seats[i], nextSideSlot + 1, isHost, isTurn, isWaiting, animateCards: animateCards, baseDealDelaySeconds: nextSideSlot * SeatDealStaggerSeconds);
                nextSideSlot++;
            }
        }

        while (nextSideSlot < seatViews.Count)
        {
            seatViews[nextSideSlot].UpdateFromState(null, nextSideSlot + 1, isHost: false, isCurrentTurn: false, isWaitingNextHand: false, animateCards: animateCards);
            nextSideSlot++;
        }
    }

    // Call UpdateAnimation() on each community card and card at a seat
    // UpdateAnimation() will do nothing if the card has not been marked to animate
    // Cards are only marked to animate when they are first delt
    private void UpdateCardAnimations()
    {
        for (int i = 0; i < communityCardViews.Count; i++)
        {
            communityCardViews[i].UpdateAnimation();
        }

        for (int i = 0; i < seatViews.Count; i++)
        {
            seatViews[i].UpdateCardAnimations();
        }
    }

    private void RestartSeatCardFadeIn(int serverSeatIndex, int cardSlotIndex)
    {
        if (!TryGetSeatUiIndex(serverSeatIndex, out int uiIndex)) { return; }
        float delay = (uiIndex * SeatDealStaggerSeconds) + (cardSlotIndex * HoleCardStaggerSeconds);
        seatViews[uiIndex].RestartCardFadeIn(cardSlotIndex, delay);
    }

    private void RestartAllSeatCardFadeIns()
    {
        for (int uiIndex = 0; uiIndex < seatViews.Count; uiIndex++)
        {
            for (int cardIdx = 0; cardIdx < PokerTableState.HandSize; cardIdx++)
            {
                float delay = (uiIndex * SeatDealStaggerSeconds) + (cardIdx * HoleCardStaggerSeconds);
                seatViews[uiIndex].RestartCardFadeIn(cardIdx, delay);
            }
        }
    }

    private bool TryGetSeatUiIndex(int serverSeatIndex, out int uiIndex)
    {
        if (seatViews.Count == 0 || serverSeatIndex < 0 || serverSeatIndex >= tableState.Seats.Count)
        {
            uiIndex = -1;
            return false;
        }

        if (localServerSeatIndex is int localIdx)
        {
            uiIndex = (serverSeatIndex - localIdx + PokerTableState.MaxSeats) % PokerTableState.MaxSeats;
            return uiIndex >= 0 && uiIndex < seatViews.Count;
        }

        int sideSlot = 1;
        for (int i = 0; i < tableState.Seats.Count && sideSlot < seatViews.Count; i++)
        {
            if (!tableState.Seats[i].IsOccupied) { continue; }
            if (i == serverSeatIndex)
            {
                uiIndex = sideSlot;
                return true;
            }
            sideSlot++;
        }

        uiIndex = -1;
        return false;
    }

    private void RefreshCommunityCards(bool animateCards)
    {
        var cards = tableState.CommunityCards;
        for (int i = 0; i < communityCardViews.Count && i < cards.Count; i++)
        {
            float delay = 0f;
            if (animateCards && i > 0 && communityCardViews[i - 1].IsAnimating)
            {
                delay = communityCardViews[i - 1].DelayRemaining + CommunityCardStaggerSeconds;
            }
            communityCardViews[i].SetSlot(cards[i], delay, animateCards);
        }
    }

    private void RefreshCenterControls()
    {
        bool gameStarted = tableState.IsGameStarted;
        bool isSeated = localServerSeatIndex.HasValue;
        bool isHost = IsLocalPlayerHost;
        bool isMyTurn = IsLocalPlayersTurn;

        if (potLabel != null)
        {
            if (gameStarted)
            {
                potLabel.Text = $"{GetStageLabel(tableState.Stage)}  |  POT: {FormatCurrency(tableState.Pot)}";
                potLabel.OverrideTextColor(PotColor);
            }
            else if (tableState.Stage == PokerStage.Showdown)
            {
                potLabel.Text = "SHOWDOWN";
                potLabel.OverrideTextColor(PotColor);
            }
            else
            {
                potLabel.Text = "POKER TABLE";
                potLabel.OverrideTextColor(TableTitleColor);
            }
        }

        if (turnLabel != null)
        {
            if (!gameStarted)
            {
                if (!string.IsNullOrWhiteSpace(tableState.StatusMessage))
                {
                    turnLabel.Text = tableState.StatusMessage;
                    turnLabel.OverrideTextColor(PotColor);
                }
                else
                {
                    turnLabel.Text = isHost ? "Click Deal to start" : (isSeated ? "Waiting for host to deal..." : "Re-interact with the table to take a seat");
                    turnLabel.OverrideTextColor(WaitingTextColor);
                }
            }
            else if (isMyTurn)
            {
                turnLabel.Text = "Your Turn";
                turnLabel.OverrideTextColor(ActiveTurnTextColor);
            }
            else if (IsLocalPlayerWaitingNextHand)
            {
                turnLabel.Text = "Sitting out — dealt in next hand";
                turnLabel.OverrideTextColor(WaitingTextColor);
            }
            else if (localServerSeatIndex is int localIdx && tableState.Seats[localIdx].HasFolded)
            {
                turnLabel.Text = "You Folded";
                turnLabel.OverrideTextColor(WaitingTextColor);
            }
            else if (tableState.CurrentTurnSeatIndex is int turnIdx
                     && turnIdx >= 0
                     && turnIdx < tableState.Seats.Count
                     && tableState.Seats[turnIdx].IsOccupied)
            {
                string turnName = tableState.Seats[turnIdx].PlayerName ?? $"Seat {turnIdx + 1}";
                turnLabel.Text = $"{turnName}'s Turn";
                turnLabel.OverrideTextColor(WaitingTextColor);
            }
            else
            {
                turnLabel.Text = string.Empty;
            }
        }

        if (newHandButton != null)
        {
            newHandButton.Visible = false;
        }

        // Dedicated controls bar below the table
        if (actionButtonsRow != null)
        {
            actionButtonsRow.Visible = isMyTurn;
        }

        if (sliderRowContainer != null)
        {
            sliderRowContainer.Visible = isMyTurn;
        }

        if (startHandButton != null)
        {
            startHandButton.Visible = !gameStarted && isHost;
        }

        if (idleLeaveButton != null)
        {
            idleLeaveButton.Visible = isSeated && (!gameStarted || IsLocalPlayerWaitingNextHand);
        }

        if (controlsHintLabel != null)
        {
            bool showHint = !isMyTurn && (!isHost || gameStarted);
            controlsHintLabel.Visible = showHint;
            if (showHint)
            {
                if (!isSeated)
                {
                    controlsHintLabel.Text = "Not seated — press E on the table to join";
                }
                else if (!gameStarted)
                {
                    controlsHintLabel.Text = "Waiting for the host to deal...";
                }
                else if (IsLocalPlayerWaitingNextHand)
                {
                    controlsHintLabel.Text = "Joined mid-hand — you will be dealt in next hand";
                }
                else if (localServerSeatIndex is int idx && tableState.Seats[idx].HasFolded)
                {
                    controlsHintLabel.Text = "You folded — waiting for hand to finish";
                }
                else
                {
                    controlsHintLabel.Text = "Waiting for your turn...";
                }
            }
        }

        if (isMyTurn && localServerSeatIndex is int activeLocalIdx)
        {
            RefreshActionControls(activeLocalIdx);
        }
    }

    private void RefreshActionControls(int localSeatIndex)
    {
        PokerSeatState localSeat = tableState.Seats[localSeatIndex];
        bool isCampaign = tableState.IsCampaign;
        int availableBalance = isCampaign
            ? (GameMain.NetworkMember == null ? lastLocalWalletBalance : localSeat.WalletBalance)
            : PokerTableState.NonCampaignMaxBet;

        int callAmount = tableState.GetCallAmount(localSeatIndex);
        bool canCheck = callAmount == 0;
        int effectiveCall = isCampaign
            ? Math.Min(callAmount, availableBalance)
            : Math.Min(callAmount, PokerTableState.NonCampaignMaxBet);
        bool canCall = callAmount > 0 && effectiveCall > 0;

        int minRaise = Math.Max(PokerTableState.NonCampaignMinBet, callAmount + 1);
        int maxRaise = availableBalance;
        bool canRaise = maxRaise >= minRaise;

        if (checkButton != null)
        {
            checkButton.Enabled = canCheck;
        }

        if (callButton != null)
        {
            callButton.Enabled = canCall;
            callButton.Text = canCall ? $"Call {effectiveCall}" : "Call";
        }

        if (raiseButton != null)
        {
            raiseButton.Enabled = canRaise;
        }

        if (foldButton != null)
        {
            foldButton.Enabled = true;
        }

        if (leaveTableButton != null)
        {
            leaveTableButton.Enabled = true;
        }

        if (canRaise)
        {
            selectedRaiseAmount = Math.Clamp(selectedRaiseAmount, minRaise, maxRaise);

            if (betSlider != null)
            {
                if (maxRaise > minRaise)
                {
                    betSlider.Enabled = true;
                    if (GUIScrollBar.DraggingBar != betSlider)
                    {
                        betSlider.Range = new Vector2(minRaise, maxRaise);
                        betSlider.BarScrollValue = selectedRaiseAmount;
                    }
                }
                else
                {
                    betSlider.Enabled = false;
                    betSlider.Range = new Vector2(minRaise, minRaise + 1);
                    betSlider.BarScroll = 0f;
                }
            }

            if (betAmountLabel != null)
            {
                betAmountLabel.Text = FormatCurrency(selectedRaiseAmount);
            }
        }
        else
        {
            if (betSlider != null)
            {
                betSlider.Enabled = false;
                betSlider.BarScroll = 0f;
            }

            if (betAmountLabel != null)
            {
                betAmountLabel.Text = "--";
            }
        }
    }

    private static string GetStageLabel(PokerStage stage) => stage switch
    {
        PokerStage.PreFlop => "PRE-FLOP",
        PokerStage.Flop => "FLOP",
        PokerStage.Turn => "TURN",
        PokerStage.River => "RIVER",
        PokerStage.Showdown => "SHOWDOWN",
        _ => "POKER"
    };

    private static string FormatCurrency(int amount)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0:N0} mk", amount);
    }

    protected override void RemoveComponentSpecific()
    {
        base.RemoveComponentSpecific();
        seatViews.Clear();
        communityCardViews.Clear();
        potLabel = null;
        turnLabel = null;
        startHandButton = null;
        newHandButton = null;
        controlsHintLabel = null;
        actionButtonsRow = null;
        sliderRowContainer = null;
        checkButton = null;
        callButton = null;
        raiseButton = null;
        foldButton = null;
        leaveTableButton = null;
        idleLeaveButton = null;
        betSlider = null;
        betAmountLabel = null;
        cardSprites?.Dispose();
        cardSprites = null;
        tableSounds?.Dispose();
        tableSounds = null;
    }
}
