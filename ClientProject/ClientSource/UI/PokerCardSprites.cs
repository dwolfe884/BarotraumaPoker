using Barotrauma;
using PokerMod.Poker;

namespace PokerMod.UI;

internal sealed class PokerCardSprites : IDisposable
{
    public Sprite? TableBackground { get; }
    public Sprite? CardBase { get; }
    public Sprite? CardSlot { get; }
    public Sprite? CardBack { get; }
    public Sprite? Spade { get; }
    public Sprite? Heart { get; }
    public Sprite? Diamond { get; }
    public Sprite? Club { get; }

    public PokerCardSprites(ContentXElement componentElement)
    {
        foreach (var subElement in componentElement.Elements())
        {
            string name = subElement.Name.ToString();
            if (name.Equals("TableBackgroundSprite", StringComparison.OrdinalIgnoreCase))
            {
                TableBackground = new Sprite(subElement);
            }
            else if (name.Equals("CardBaseSprite", StringComparison.OrdinalIgnoreCase))
            {
                CardBase = new Sprite(subElement);
            }
            else if (name.Equals("CardSlotSprite", StringComparison.OrdinalIgnoreCase))
            {
                CardSlot = new Sprite(subElement);
            }
            else if (name.Equals("CardBackSprite", StringComparison.OrdinalIgnoreCase))
            {
                CardBack = new Sprite(subElement);
            }
            else if (name.Equals("SuitSpadeSprite", StringComparison.OrdinalIgnoreCase))
            {
                Spade = new Sprite(subElement);
            }
            else if (name.Equals("SuitHeartSprite", StringComparison.OrdinalIgnoreCase))
            {
                Heart = new Sprite(subElement);
            }
            else if (name.Equals("SuitDiamondSprite", StringComparison.OrdinalIgnoreCase))
            {
                Diamond = new Sprite(subElement);
            }
            else if (name.Equals("SuitClubSprite", StringComparison.OrdinalIgnoreCase))
            {
                Club = new Sprite(subElement);
            }
        }
    }

    public Sprite? GetSuitSprite(Suit suit) => suit switch
    {
        Suit.Spades => Spade,
        Suit.Hearts => Heart,
        Suit.Diamonds => Diamond,
        Suit.Clubs => Club,
        _ => null
    };

    public void Dispose()
    {
        TableBackground?.Remove();
        CardBase?.Remove();
        CardSlot?.Remove();
        CardBack?.Remove();
        Spade?.Remove();
        Heart?.Remove();
        Diamond?.Remove();
        Club?.Remove();
    }
}
