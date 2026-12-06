namespace PokerMod.Poker;

public sealed class Deck
{
    private readonly List<Card> cards = new(52);
    private int nextIndex;

    public int RemainingCount => cards.Count - nextIndex;

    public void ResetAndShuffle()
    {
        cards.Clear();
        foreach (Suit suit in Enum.GetValues<Suit>())
        {
            foreach (Rank rank in Enum.GetValues<Rank>())
            {
                cards.Add(new Card(rank, suit));
            }
        }

        // Fisher-Yates shuffle
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }

        nextIndex = 0;
    }

    public Card DealOne()
    {
        if (nextIndex >= cards.Count)
        {
            ResetAndShuffle();
        }

        return cards[nextIndex++];
    }

    public List<Card> Deal(int count)
    {
        var dealt = new List<Card>(count);
        for (int i = 0; i < count; i++)
        {
            dealt.Add(DealOne());
        }
        return dealt;
    }
}
