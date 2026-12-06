namespace PokerMod.Poker;

public readonly record struct CardSlotState(Card? Card, bool IsFaceDown)
{
    public static CardSlotState Empty => new(null, false);
    public static CardSlotState Hidden => new(null, true);
    public static CardSlotState FaceUp(Card card) => new(card, false);

    public bool HasCard => Card.HasValue || IsFaceDown;
}

public sealed class PokerSeatState
{
    private readonly CardSlotState[] cardSlots = new CardSlotState[PokerTableState.HandSize];

    public int SeatIndex { get; }
    public byte? OwnerSessionId { get; set; }
    public string? PlayerName { get; set; }
    public int WalletBalance { get; set; }
    public int CurrentBet { get; set; }
    public bool HasFolded { get; set; }
    public bool IsInCurrentHand { get; set; }
    public bool HasActedThisRound { get; set; }
    public bool IsAllIn { get; set; }
    public bool IsOccupied => !string.IsNullOrEmpty(PlayerName) || OwnerSessionId.HasValue;
    public bool IsActiveInHand => IsOccupied && IsInCurrentHand && !HasFolded;
    public IReadOnlyList<CardSlotState> CardSlots => cardSlots;

    public int DealtCardCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < cardSlots.Length; i++)
            {
                if (cardSlots[i].HasCard) { count++; }
            }
            return count;
        }
    }

    public PokerSeatState(int seatIndex, string? playerName = null)
    {
        SeatIndex = seatIndex;
        PlayerName = playerName;
    }

    public void SetHand(IReadOnlyList<Card> cards)
    {
        ClearHand();
        IsInCurrentHand = true;
        int count = Math.Min(cards.Count, cardSlots.Length);
        for (int i = 0; i < count; i++)
        {
            cardSlots[i] = CardSlotState.FaceUp(cards[i]);
        }
    }

    public void SetCard(int slotIndex, Card card)
    {
        if (slotIndex < 0 || slotIndex >= cardSlots.Length) { return; }
        if (slotIndex == 0)
        {
            ClearCards();
            HasFolded = false;
            IsInCurrentHand = true;
        }

        cardSlots[slotIndex] = CardSlotState.FaceUp(card);
    }

    public void RevealCard(int slotIndex, Card card)
    {
        if (slotIndex < 0 || slotIndex >= cardSlots.Length) { return; }
        cardSlots[slotIndex] = CardSlotState.FaceUp(card);
    }

    public void SetHiddenCard(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= cardSlots.Length) { return; }
        if (slotIndex == 0)
        {
            ClearCards();
            HasFolded = false;
            IsInCurrentHand = true;
        }

        cardSlots[slotIndex] = CardSlotState.Hidden;
    }

    public void SetHiddenCardCount(int count)
    {
        int clamped = Math.Clamp(count, 0, cardSlots.Length);
        for (int i = 0; i < cardSlots.Length; i++)
        {
            cardSlots[i] = i < clamped ? CardSlotState.Hidden : CardSlotState.Empty;
        }
    }

    public void ResetForNextStreet()
    {
        CurrentBet = 0;
        HasActedThisRound = false;
    }

    public void Fold()
    {
        HasFolded = true;
        HasActedThisRound = true;
        ClearCards();
    }

    public void ClearCards()
    {
        for (int i = 0; i < cardSlots.Length; i++)
        {
            cardSlots[i] = CardSlotState.Empty;
        }
    }

    public void ClearHand()
    {
        CurrentBet = 0;
        HasFolded = false;
        IsInCurrentHand = false;
        HasActedThisRound = false;
        IsAllIn = false;
        ClearCards();
    }

    public void ClearSeat()
    {
        OwnerSessionId = null;
        PlayerName = null;
        WalletBalance = 0;
        ClearHand();
    }
}
