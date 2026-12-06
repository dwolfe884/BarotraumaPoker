using Barotrauma;

namespace PokerMod.Poker;

public enum PokerNetHeader
{
    StartHand,
    LeaveTable,
    PlayerAction,
    SeatUpdated,
    TableStateUpdated,
    CardDealt,
    HiddenCardDealt,
    CommunityCardDealt,
    ShowdownCardRevealed
}

public enum PokerStage
{
    Waiting,
    PreFlop,
    Flop,
    Turn,
    River,
    Showdown
}

// Leave isn't an action since it's fold+leave seat
public enum PokerPlayerAction
{
    Check,
    Call,
    Raise,
    Fold
}

[NetworkSerialize]
public readonly record struct StartHandRequest(ushort TableItemId) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct LeaveTableRequest(ushort TableItemId) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct PlayerActionRequest(
    ushort TableItemId,
    PokerPlayerAction Action,
    int Amount) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct SeatUpdated(
    ushort TableItemId,
    int SeatIndex,
    string PlayerName,
    bool IsOccupied,
    bool IsLocalPlayer,
    bool IsHost,
    int CardCount,
    int WalletBalance,
    int CurrentBet,
    bool HasFolded,
    bool IsInCurrentHand) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct TableStateUpdated(
    ushort TableItemId,
    PokerStage Stage,
    bool IsGameStarted,
    int Pot,
    int CurrentBet,
    int CurrentTurnSeatIndex,
    bool IsCampaign,
    string StatusMessage) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct CardDealt(
    ushort TableItemId,
    int SeatIndex,
    string PlayerName,
    int CardSlotIndex,
    Rank Rank,
    Suit Suit) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct HiddenCardDealt(
    ushort TableItemId,
    int SeatIndex,
    string PlayerName,
    int CardSlotIndex) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct CommunityCardDealt(
    ushort TableItemId,
    int CommunitySlotIndex,
    Rank Rank,
    Suit Suit,
    bool IsNewlyDealt) : INetSerializableStruct;

[NetworkSerialize]
public readonly record struct ShowdownCardRevealed(
    ushort TableItemId,
    int SeatIndex,
    int CardSlotIndex,
    Rank Rank,
    Suit Suit,
    bool IsNewlyRevealed) : INetSerializableStruct;
