using Barotrauma;
using Barotrauma.Sounds;
using Microsoft.Xna.Framework;

namespace PokerMod.Audio;

internal sealed class PokerTableSounds : IDisposable
{
    private const double MinReplayIntervalSeconds = 0.25;

    private readonly Sound? dealSound;
    private readonly Sound? foldSound;
    private readonly Sound? revealSound;

    private double lastDealPlayedTime = double.NegativeInfinity;
    private double lastFoldPlayedTime = double.NegativeInfinity;
    private double lastRevealPlayedTime = double.NegativeInfinity;

    public PokerTableSounds(ContentXElement componentElement)
    {
        foreach (var subElement in componentElement.Elements())
        {
            string name = subElement.Name.ToString();
            if (name.Equals("DealSound", StringComparison.OrdinalIgnoreCase))
            {
                dealSound = TryLoadSound(subElement);
            }
            else if (name.Equals("FoldSound", StringComparison.OrdinalIgnoreCase))
            {
                foldSound = TryLoadSound(subElement);
            }
            else if (name.Equals("RevealSound", StringComparison.OrdinalIgnoreCase))
            {
                revealSound = TryLoadSound(subElement);
            }
        }
    }

    public void PlayDeal(Item tableItem) => TryPlayWorldSound(dealSound, tableItem, ref lastDealPlayedTime);

    public void PlayFold(Item tableItem) => TryPlayWorldSound(foldSound, tableItem, ref lastFoldPlayedTime);

    public void PlayReveal(Item tableItem) => TryPlayWorldSound(revealSound, tableItem, ref lastRevealPlayedTime);

    private static Sound? TryLoadSound(ContentXElement element)
    {
        if (GameMain.SoundManager is null || GameMain.SoundManager.Disabled)
        {
            return null;
        }

        try
        {
            return GameMain.SoundManager.LoadSound(element, stream: false);
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"PokerTable: Failed to load sound '{element.Name}': {ex.Message}", Color.Yellow);
            return null;
        }
    }

    private static void TryPlayWorldSound(Sound? sound, Item tableItem, ref double lastPlayedTime)
    {
        if (sound is null || sound.Disposed || sound.Loading) { return; }
        if (GameMain.SoundManager is null || GameMain.SoundManager.Disabled) { return; }
        if (GameMain.Client?.MidRoundSyncing ?? false) { return; }
        if (tableItem.Removed || tableItem.Submarine is { IsAboveLevel: true }) { return; }

        double now = Timing.TotalTime;
        if (now >= lastPlayedTime && now - lastPlayedTime < MinReplayIntervalSeconds) { return; }

        float pitch = 0.97f + (Random.Shared.NextSingle() * 0.06f);
        SoundPlayer.PlaySound(
            sound,
            tableItem.WorldPosition,
            volume: sound.BaseGain,
            range: sound.BaseFar,
            freqMult: pitch,
            hullGuess: tableItem.CurrentHull);

        lastPlayedTime = now;
    }

    public void Dispose()
    {
        dealSound?.Dispose();
        foldSound?.Dispose();
        revealSound?.Dispose();
    }
}
