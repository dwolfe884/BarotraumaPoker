namespace PokerMod.Poker;

public enum HandCategory
{
    HighCard = 0,
    OnePair = 1,
    TwoPair = 2,
    ThreeOfAKind = 3,
    Straight = 4,
    Flush = 5,
    FullHouse = 6,
    FourOfAKind = 7,
    StraightFlush = 8,
    RoyalFlush = 9
}

public readonly record struct EvaluatedHand(HandCategory Category, long Score) : IComparable<EvaluatedHand>
{
    public int CompareTo(EvaluatedHand other) => Score.CompareTo(other.Score);

    public string DisplayName => Category switch
    {
        HandCategory.RoyalFlush => "Royal Flush",
        HandCategory.StraightFlush => "Straight Flush",
        HandCategory.FourOfAKind => "Four of a Kind",
        HandCategory.FullHouse => "Full House",
        HandCategory.Flush => "Flush",
        HandCategory.Straight => "Straight",
        HandCategory.ThreeOfAKind => "Three of a Kind",
        HandCategory.TwoPair => "Two Pair",
        HandCategory.OnePair => "One Pair",
        _ => "High Card"
    };
}

public static class PokerHandEvaluator
{
    /// <summary>
    /// Evaluates the best 5-card Texas Hold'em hand from 5 to 7 cards (e.g. 2 hole cards + 5 community cards).
    /// </summary>
    public static EvaluatedHand EvaluateBestHand(IReadOnlyList<Card> cards)
    {
        if (cards.Count < 5)
        {
            return new EvaluatedHand(HandCategory.HighCard, 0);
        }

        if (cards.Count == 5)
        {
            return EvaluateFiveCards(cards[0], cards[1], cards[2], cards[3], cards[4]);
        }

        EvaluatedHand best = default;
        bool hasBest = false;
        int n = cards.Count;

        for (int a = 0; a < n - 4; a++)
        {
            for (int b = a + 1; b < n - 3; b++)
            {
                for (int c = b + 1; c < n - 2; c++)
                {
                    for (int d = c + 1; d < n - 1; d++)
                    {
                        for (int e = d + 1; e < n; e++)
                        {
                            EvaluatedHand current = EvaluateFiveCards(cards[a], cards[b], cards[c], cards[d], cards[e]);
                            if (!hasBest || current.CompareTo(best) > 0)
                            {
                                best = current;
                                hasBest = true;
                            }
                        }
                    }
                }
            }
        }

        return best;
    }

    private static EvaluatedHand EvaluateFiveCards(Card c0, Card c1, Card c2, Card c3, Card c4)
    {
        bool isFlush = c0.Suit == c1.Suit
            && c1.Suit == c2.Suit
            && c2.Suit == c3.Suit
            && c3.Suit == c4.Suit;

        Span<int> ranks = stackalloc int[5]
        {
            (int)c0.Rank,
            (int)c1.Rank,
            (int)c2.Rank,
            (int)c3.Rank,
            (int)c4.Rank
        };

        // Sort ranks descending (5-element insertion sort)
        for (int i = 1; i < 5; i++)
        {
            int key = ranks[i];
            int j = i - 1;
            while (j >= 0 && ranks[j] < key)
            {
                ranks[j + 1] = ranks[j];
                j--;
            }
            ranks[j + 1] = key;
        }

        // Count occurrences of each distinct rank (already descending by rank)
        Span<int> groupRanks = stackalloc int[5];
        Span<int> groupCounts = stackalloc int[5];
        int groupCount = 0;

        for (int i = 0; i < 5; i++)
        {
            if (groupCount > 0 && groupRanks[groupCount - 1] == ranks[i])
            {
                groupCounts[groupCount - 1]++;
            }
            else
            {
                groupRanks[groupCount] = ranks[i];
                groupCounts[groupCount] = 1;
                groupCount++;
            }
        }

        // Sort groups by count descending, then rank descending
        for (int i = 1; i < groupCount; i++)
        {
            int keyRank = groupRanks[i];
            int keyCount = groupCounts[i];
            int j = i - 1;
            while (j >= 0 && (groupCounts[j] < keyCount || (groupCounts[j] == keyCount && groupRanks[j] < keyRank)))
            {
                groupRanks[j + 1] = groupRanks[j];
                groupCounts[j + 1] = groupCounts[j];
                j--;
            }
            groupRanks[j + 1] = keyRank;
            groupCounts[j + 1] = keyCount;
        }

        // Check straight (requires 5 distinct ranks)
        bool isStraight = false;
        int straightHigh = 0;
        if (groupCount == 5)
        {
            if (ranks[0] - ranks[4] == 4)
            {
                isStraight = true;
                straightHigh = ranks[0];
            }
            else if (ranks[0] == (int)Rank.Ace && ranks[1] == 5 && ranks[2] == 4 && ranks[3] == 3 && ranks[4] == 2)
            {
                // Ace-low wheel straight (A-2-3-4-5)
                isStraight = true;
                straightHigh = 5;
            }
        }

        if (isFlush && isStraight)
        {
            HandCategory cat = straightHigh == (int)Rank.Ace ? HandCategory.RoyalFlush : HandCategory.StraightFlush;
            return MakeHand(cat, straightHigh);
        }

        if (groupCounts[0] == 4)
        {
            return MakeHand(HandCategory.FourOfAKind, groupRanks[0], groupRanks[1]);
        }

        if (groupCounts[0] == 3 && groupCounts[1] == 2)
        {
            return MakeHand(HandCategory.FullHouse, groupRanks[0], groupRanks[1]);
        }

        if (isFlush)
        {
            return MakeHand(HandCategory.Flush, ranks[0], ranks[1], ranks[2], ranks[3], ranks[4]);
        }

        if (isStraight)
        {
            return MakeHand(HandCategory.Straight, straightHigh);
        }

        if (groupCounts[0] == 3)
        {
            return MakeHand(HandCategory.ThreeOfAKind, groupRanks[0], groupRanks[1], groupRanks[2]);
        }

        if (groupCounts[0] == 2 && groupCounts[1] == 2)
        {
            return MakeHand(HandCategory.TwoPair, groupRanks[0], groupRanks[1], groupRanks[2]);
        }

        if (groupCounts[0] == 2)
        {
            return MakeHand(HandCategory.OnePair, groupRanks[0], groupRanks[1], groupRanks[2], groupRanks[3]);
        }

        return MakeHand(HandCategory.HighCard, ranks[0], ranks[1], ranks[2], ranks[3], ranks[4]);
    }

    private static EvaluatedHand MakeHand(HandCategory category, int k0 = 0, int k1 = 0, int k2 = 0, int k3 = 0, int k4 = 0)
    {
        long score = ((long)category << 20)
            | ((long)k0 << 16)
            | ((long)k1 << 12)
            | ((long)k2 << 8)
            | ((long)k3 << 4)
            | (long)k4;
        return new EvaluatedHand(category, score);
    }
}
