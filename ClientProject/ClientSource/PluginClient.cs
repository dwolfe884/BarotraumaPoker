using Barotrauma;
using PokerMod.Poker;

namespace PokerMod;

public partial class Plugin
{

    //Register all handlers for when a client receives a message from the server
    public partial void InitProjectSpecific()
    {
        GameNetwork.RegisterHandler<PokerNetHeader, SeatUpdated>(PokerNetHeader.SeatUpdated, OnSeatUpdatedReceived);
        GameNetwork.RegisterHandler<PokerNetHeader, TableStateUpdated>(PokerNetHeader.TableStateUpdated, OnTableStateUpdatedReceived);
        GameNetwork.RegisterHandler<PokerNetHeader, CardDealt>(PokerNetHeader.CardDealt, OnCardDealtReceived);
        GameNetwork.RegisterHandler<PokerNetHeader, HiddenCardDealt>(PokerNetHeader.HiddenCardDealt, OnHiddenCardDealtReceived);
        GameNetwork.RegisterHandler<PokerNetHeader, CommunityCardDealt>(PokerNetHeader.CommunityCardDealt, OnCommunityCardDealtReceived);
        GameNetwork.RegisterHandler<PokerNetHeader, ShowdownCardRevealed>(PokerNetHeader.ShowdownCardRevealed, OnShowdownCardRevealedReceived);
    }

    // Run when a player joins, leaves, bets, or updates their cards
    private static void OnSeatUpdatedReceived(SeatUpdated data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplySeatUpdate(data);
        }
    }

    // Run when the table has an update like the game starts, changes phases, pot increases, or turn changes
    private static void OnTableStateUpdatedReceived(TableStateUpdated data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplyTableStateUpdate(data);
        }
    }

    // Run when the server sends a specific client a card from the deck
    private static void OnCardDealtReceived(CardDealt data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplyDealtCard(
                data.SeatIndex,
                data.PlayerName,
                data.CardSlotIndex,
                new Card(data.Rank, data.Suit));
        }
    }

    // Run when the server tells a specific client that another player has been given a card
    // This request does not contain value data so the card is shown face down
    private static void OnHiddenCardDealtReceived(HiddenCardDealt data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplyHiddenDealtCard(
                data.SeatIndex,
                data.PlayerName,
                data.CardSlotIndex);
        }
    }

    // Run when the server tells a client that a card has been added to the community
    // cards in the center of the table
    private static void OnCommunityCardDealtReceived(CommunityCardDealt data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplyCommunityCard(
                data.CommunitySlotIndex,
                new Card(data.Rank, data.Suit),
                data.IsNewlyDealt);
        }
    }

    // Run when the server reveals all other players cards at the end of a hand
    private static void OnShowdownCardRevealedReceived(ShowdownCardRevealed data)
    {
        // Ensure the request data points to a valid instance of a poker table
        if (Entity.FindEntityByID(data.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ApplyShowdownCardReveal(
                data.SeatIndex,
                data.CardSlotIndex,
                new Card(data.Rank, data.Suit),
                data.IsNewlyRevealed);
        }
    }
}
