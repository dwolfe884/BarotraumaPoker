using Barotrauma;
using Barotrauma.Networking;
using PokerMod.Poker;

namespace PokerMod;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        GameNetwork.RegisterHandler<PokerNetHeader, StartHandRequest>(PokerNetHeader.StartHand, OnStartHandRequested);
        GameNetwork.RegisterHandler<PokerNetHeader, LeaveTableRequest>(PokerNetHeader.LeaveTable, OnLeaveTableRequested);
        GameNetwork.RegisterHandler<PokerNetHeader, PlayerActionRequest>(PokerNetHeader.PlayerAction, OnPlayerActionRequested);
    }

    // Sever handler for when the host of a table (client) sends a start game request to us (server)
    private static void OnStartHandRequested(StartHandRequest request, Client client)
    {
        if (Entity.FindEntityByID(request.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.StartNewHand(client.SessionId);
        }
    }

    // Server handler for when a player (client) leaves the table
    private static void OnLeaveTableRequested(LeaveTableRequest request, Client client)
    {
        if (Entity.FindEntityByID(request.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.LeaveTable(client.SessionId);
        }
    }

    // Handler for when a player (client) sends an action
    private static void OnPlayerActionRequested(PlayerActionRequest request, Client client)
    {
        if (Entity.FindEntityByID(request.TableItemId) is Item tableItem
            && tableItem.GetComponent<PokerTable>() is { } pokerTable)
        {
            pokerTable.ProcessPlayerAction(request.Action, request.Amount, client.SessionId);
        }
    }
}
