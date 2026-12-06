using Barotrauma;
using Microsoft.Xna.Framework;
using PokerMod.Poker;

namespace PokerMod.UI;

internal sealed class PokerCardView
{
    private const float CardAspectRatio = 128f / 180f;
    private const float FadeInDurationSeconds = 0.28f;

    private static readonly Color BlackSuitColor = new(26, 28, 34);
    private static readonly Color RedSuitColor = new(168, 36, 36);

    private readonly PokerCardSprites sprites;
    private readonly GUIImage slotBackgroundImage;
    private readonly GUIImage cardFaceImage;
    private readonly GUITextBlock topLeftRank;
    private readonly GUIImage topLeftSuit;
    private readonly GUIImage centerSuit;
    private readonly GUIImage bottomRightSuit;
    private readonly GUITextBlock bottomRightRank;

    private CardSlotState currentSlotState = CardSlotState.Empty;
    private Color currentInkColor = BlackSuitColor;
    private bool isFaceUp;
    private bool isAnimating;
    private double fadeStartTime;
    private float currentAlpha = 1f;

    public GUIFrame Container { get; }
    public bool IsAnimating => isAnimating;
    public float DelayRemaining => isAnimating ? (float)Math.Max(0.0, fadeStartTime - Timing.TotalTime) : 0f;

    public PokerCardView(RectTransform parent, PokerCardSprites sprites)
    {
        this.sprites = sprites;

        Container = new GUIFrame(
            new RectTransform(new Vector2(CardAspectRatio, 1.0f), parent, Anchor.Center, scaleBasis: ScaleBasis.BothHeight),
            style: null,
            color: Color.Transparent)
        {
            CanBeFocused = false
        };

        slotBackgroundImage = new GUIImage(
            new RectTransform(Vector2.One, Container.RectTransform, Anchor.Center),
            sprites.CardSlot,
            scaleToFit: true)
        {
            CanBeFocused = false
        };

        cardFaceImage = new GUIImage(
            new RectTransform(Vector2.One, Container.RectTransform, Anchor.Center),
            sprites.CardBack,
            scaleToFit: true)
        {
            CanBeFocused = false,
            Visible = false
        };

        topLeftRank = CreateRankTextBlock(Anchor.TopLeft, new Vector2(0.08f, 0.06f));
        topLeftSuit = CreateSuitImage(Anchor.TopLeft, new Vector2(0.11f, 0.21f), new Vector2(0.22f, 0.14f));
        centerSuit = CreateSuitImage(Anchor.Center, Vector2.Zero, new Vector2(0.46f, 0.34f));
        bottomRightSuit = CreateSuitImage(Anchor.BottomRight, new Vector2(0.11f, 0.21f), new Vector2(0.22f, 0.14f));
        bottomRightRank = CreateRankTextBlock(Anchor.BottomRight, new Vector2(0.08f, 0.06f));

        SetSlot(CardSlotState.Empty, animate: false);
    }

    public void SetSlot(CardSlotState slotState, float dealDelaySeconds = 0f, bool animate = true)
    {
        if (slotState == currentSlotState) { return; }

        currentSlotState = slotState;

        if (!slotState.HasCard)
        {
            isFaceUp = false;
            isAnimating = false;
            currentAlpha = 0f;
            cardFaceImage.Visible = false;
            HideFaceOverlays();
            return;
        }

        if (slotState.IsFaceDown)
        {
            isFaceUp = false;
            cardFaceImage.Sprite = sprites.CardBack;
            HideFaceOverlays();
        }
        else
        {
            Card value = slotState.Card!.Value;
            isFaceUp = true;
            currentInkColor = value.IsRed ? RedSuitColor : BlackSuitColor;
            Sprite? suitSprite = sprites.GetSuitSprite(value.Suit);
            string rankText = value.RankText;

            cardFaceImage.Sprite = sprites.CardBase;
            topLeftRank.Text = rankText;
            bottomRightRank.Text = rankText;
            topLeftSuit.Sprite = suitSprite;
            centerSuit.Sprite = suitSprite;
            bottomRightSuit.Sprite = suitSprite;
        }

        if (animate)
        {
            StartFadeIn(dealDelaySeconds);
        }
        else
        {
            isAnimating = false;
            ApplyAlpha(1f);
        }
    }

    public void RestartFadeIn(float dealDelaySeconds = 0f)
    {
        if (!currentSlotState.HasCard) { return; }
        StartFadeIn(dealDelaySeconds);
    }

    public void UpdateAnimation()
    {
        // If the card has not been marked to animate in skip this
        if (!isAnimating) { return; }

        double elapsed = Timing.TotalTime - fadeStartTime;
        if (elapsed <= 0.0)
        {
            if (currentAlpha > 0f)
            {
                ApplyAlpha(0f);
            }
            return;
        }

        float t = (float)Math.Clamp(elapsed / FadeInDurationSeconds, 0.0, 1.0);
        float eased = 1f - ((1f - t) * (1f - t));
        ApplyAlpha(eased);

        if (t >= 1f)
        {
            isAnimating = false;
        }
    }

    private void StartFadeIn(float dealDelaySeconds)
    {
        fadeStartTime = Timing.TotalTime + Math.Max(0f, dealDelaySeconds);
        isAnimating = true;
        ApplyAlpha(0f);
    }

    private void ApplyAlpha(float alpha)
    {
        currentAlpha = alpha;
        bool visible = currentSlotState.HasCard && alpha > 0.001f;

        cardFaceImage.Visible = visible && cardFaceImage.Sprite != null;
        if (cardFaceImage.Visible)
        {
            Color cardTint = Color.White * alpha;
            cardFaceImage.Color = cardTint;
            cardFaceImage.HoverColor = cardTint;
            cardFaceImage.SelectedColor = cardTint;
            cardFaceImage.PressedColor = cardTint;
        }

        if (!visible || !isFaceUp)
        {
            HideFaceOverlays();
            return;
        }

        Color inkTint = currentInkColor * alpha;

        topLeftRank.OverrideTextColor(inkTint);
        topLeftRank.Visible = true;

        bottomRightRank.OverrideTextColor(inkTint);
        bottomRightRank.Visible = true;

        ApplySuitTint(topLeftSuit, inkTint);
        ApplySuitTint(centerSuit, inkTint);
        ApplySuitTint(bottomRightSuit, inkTint);
    }

    private void HideFaceOverlays()
    {
        topLeftRank.Visible = false;
        topLeftSuit.Visible = false;
        centerSuit.Visible = false;
        bottomRightSuit.Visible = false;
        bottomRightRank.Visible = false;
    }

    private GUITextBlock CreateRankTextBlock(Anchor anchor, Vector2 relativeOffset)
    {
        var rectT = new RectTransform(new Vector2(0.28f, 0.15f), Container.RectTransform, anchor)
        {
            RelativeOffset = relativeOffset
        };

        return new GUITextBlock(
            rectT,
            string.Empty,
            textColor: BlackSuitColor,
            font: GUIStyle.SubHeadingFont,
            textAlignment: Alignment.Center,
            style: null)
        {
            CanBeFocused = false,
            Padding = Vector4.Zero,
            AutoScaleHorizontal = true,
            AutoScaleVertical = true
        };
    }

    private GUIImage CreateSuitImage(Anchor anchor, Vector2 relativeOffset, Vector2 relativeSize)
    {
        var rectT = new RectTransform(relativeSize, Container.RectTransform, anchor)
        {
            RelativeOffset = relativeOffset
        };

        return new GUIImage(rectT, sprites.Spade, scaleToFit: true)
        {
            CanBeFocused = false
        };
    }

    private static void ApplySuitTint(GUIImage image, Color tint)
    {
        image.Color = tint;
        image.HoverColor = tint;
        image.SelectedColor = tint;
        image.PressedColor = tint;
        image.Visible = image.Sprite != null;
    }
}
