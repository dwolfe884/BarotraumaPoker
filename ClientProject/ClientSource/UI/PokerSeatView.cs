using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using PokerMod.Poker;

namespace PokerMod.UI;

internal sealed class PokerSeatView
{
    private const float CardStaggerSeconds = 0.12f;

    private static readonly Color PlateBackgroundColor = new(18, 22, 26, 220);
    private static readonly Color LocalBorderColor = new(210, 180, 110, 230);
    private static readonly Color TurnBorderColor = new(105, 235, 130, 245);
    private static readonly Color EmptyBorderColor = new(115, 125, 135, 150);
    private static readonly Color LocalTextColor = new(242, 234, 214);
    private static readonly Color EmptyTextColor = new(165, 170, 175);
    private static readonly Color BalanceTextColor = new(235, 200, 95);

    private readonly List<PokerCardView> cardViews = new(PokerTableState.HandSize);
    private readonly GUIFrame infoPlate;
    private readonly GUITextBlock nameLabel;
    private readonly GUITextBlock balanceLabel;
    private readonly bool isLocalSeat;

    public GUIFrame Container { get; }

    public PokerSeatView(
        RectTransform parent,
        Vector2 relativeSize,
        Anchor anchor,
        Vector2 relativeOffset,
        PokerCardSprites sprites,
        bool isLocalSeat)
    {
        this.isLocalSeat = isLocalSeat;

        var containerRect = new RectTransform(relativeSize, parent, anchor)
        {
            RelativeOffset = relativeOffset
        };

        Container = new GUIFrame(containerRect, style: null, color: Color.Transparent)
        {
            CanBeFocused = false
        };

        var layout = new GUILayoutGroup(
            new RectTransform(Vector2.One, Container.RectTransform, Anchor.Center),
            isHorizontal: false,
            childAnchor: Anchor.TopCenter)
        {
            RelativeSpacing = 0.04f
        };

        var cardsRow = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.62f), layout.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            RelativeSpacing = 0.04f
        };

        for (int i = 0; i < PokerTableState.HandSize; i++)
        {
            var slotContainer = new GUIFrame(
                new RectTransform(new Vector2(0.48f, 1.0f), cardsRow.RectTransform),
                style: null,
                color: Color.Transparent)
            {
                CanBeFocused = false
            };

            cardViews.Add(new PokerCardView(slotContainer.RectTransform, sprites));
        }

        infoPlate = new GUIFrame(
            new RectTransform(new Vector2(0.92f, 0.34f), layout.RectTransform),
            style: null,
            color: PlateBackgroundColor)
        {
            CanBeFocused = false,
            OutlineColor = isLocalSeat ? LocalBorderColor : EmptyBorderColor
        };

        var infoLayout = new GUILayoutGroup(
            new RectTransform(new Vector2(0.94f, 0.92f), infoPlate.RectTransform, Anchor.Center),
            isHorizontal: false,
            childAnchor: Anchor.TopCenter);

        nameLabel = new GUITextBlock(
            new RectTransform(new Vector2(1.0f, 0.54f), infoLayout.RectTransform),
            string.Empty,
            textColor: isLocalSeat ? LocalTextColor : EmptyTextColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.Center,
            style: null)
        {
            CanBeFocused = false,
            Padding = new Vector4(4f, 0f, 4f, 0f),
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };

        balanceLabel = new GUITextBlock(
            new RectTransform(new Vector2(1.0f, 0.46f), infoLayout.RectTransform),
            string.Empty,
            textColor: BalanceTextColor,
            font: GUIStyle.Font,
            textAlignment: Alignment.Center,
            style: null)
        {
            CanBeFocused = false,
            Padding = new Vector4(4f, 0f, 4f, 0f),
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };
    }

    public void UpdateFromState(
        PokerSeatState? seatState,
        int fallbackSeatNumber,
        bool isHost = false,
        bool isCurrentTurn = false,
        bool isWaitingNextHand = false,
        string? displayNameOverride = null,
        int? balanceOverride = null,
        bool animateCards = true,
        float baseDealDelaySeconds = 0f)
    {
        bool occupied = (seatState?.IsOccupied ?? false) || isLocalSeat;
        bool hasFolded = seatState?.HasFolded ?? false;
        bool dimmed = hasFolded || isWaitingNextHand;
        string baseName = displayNameOverride
            ?? (seatState is { IsOccupied: true } ? seatState.PlayerName! : $"Seat {fallbackSeatNumber} (Empty)");
        string labelText = isHost && occupied ? $"{baseName} (Host)" : baseName;

        Color borderColor = dimmed
            ? EmptyBorderColor
            : (isCurrentTurn && occupied
                ? TurnBorderColor
                : (isLocalSeat || isHost ? LocalBorderColor : EmptyBorderColor));
        infoPlate.OutlineColor = borderColor;

        nameLabel.Text = labelText;
        nameLabel.OverrideTextColor(occupied && !dimmed ? LocalTextColor : EmptyTextColor);

        if (occupied)
        {
            int balance = balanceOverride ?? seatState?.WalletBalance ?? 0;
            int currentBet = seatState?.CurrentBet ?? 0;
            if (hasFolded)
            {
                balanceLabel.Text = $"{FormatCurrency(balance)} | Folded";
                balanceLabel.OverrideTextColor(EmptyTextColor);
            }
            else if (isWaitingNextHand)
            {
                balanceLabel.Text = $"{FormatCurrency(balance)} | Waiting";
                balanceLabel.OverrideTextColor(EmptyTextColor);
            }
            else
            {
                balanceLabel.Text = currentBet > 0
                    ? $"{FormatCurrency(balance)} | Bet {FormatCurrency(currentBet)}"
                    : FormatCurrency(balance);
                balanceLabel.OverrideTextColor(BalanceTextColor);
            }
            balanceLabel.Visible = true;
        }
        else
        {
            balanceLabel.Text = string.Empty;
            balanceLabel.Visible = false;
        }

        var slots = seatState?.CardSlots;
        for (int i = 0; i < cardViews.Count; i++)
        {
            CardSlotState slotState = slots != null && i < slots.Count
                ? slots[i]
                : CardSlotState.Empty;
            float delay = baseDealDelaySeconds;
            if (animateCards && i > 0 && cardViews[i - 1].IsAnimating)
            {
                delay = cardViews[i - 1].DelayRemaining + CardStaggerSeconds;
            }
            cardViews[i].SetSlot(slotState, delay, animateCards);
        }
    }

    public void RestartCardFadeIn(int cardSlotIndex, float dealDelaySeconds)
    {
        if (cardSlotIndex < 0 || cardSlotIndex >= cardViews.Count) { return; }
        cardViews[cardSlotIndex].RestartFadeIn(dealDelaySeconds);
    }

    public void UpdateCardAnimations()
    {
        for (int i = 0; i < cardViews.Count; i++)
        {
            cardViews[i].UpdateAnimation();
        }
    }

    private static string FormatCurrency(int balance)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0:N0} mk", balance);
    }
}
