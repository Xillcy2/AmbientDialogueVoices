using System.Numerics;
using System.Threading;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;

namespace AmbientDialogueVoices;

internal sealed class FirstGreeting
{
    private const string Greeting = "Good day!";
    private static readonly SpeechOptions Background = new() { Holds = false, OnlyWhenFree = true };
    private Request? _request;
    private int _result;
    private bool _waiting, _finished;
    private double _safeSeconds;
    private double _nextScan;

    private sealed record Request(CharacterId Speaker);

    internal void Observe(WorldSnapshot snapshot, Vector3 focus, double seconds, bool quiet, bool alreadyPlayed, float range)
    {
        if (_finished) return;
        int result = Interlocked.Exchange(ref _result, 0);
        if (alreadyPlayed || result == 1)
        {
            _finished = true;
            Interlocked.Exchange(ref _request, null);
            return;
        }

        if (_waiting && result == -1)
            _waiting = false;
        if (!quiet)
        {
            if (Interlocked.Exchange(ref _request, null) is not null) _waiting = false;
            return;
        }
        if (_waiting || snapshot.Characters.Count == 0) return;

        _safeSeconds += Math.Clamp(seconds, 0, 0.25);
        if (_safeSeconds < 6 || _safeSeconds < _nextScan)
            return;
        _nextScan = _safeSeconds + 1;

        var speaker = FindSpeaker(snapshot, focus, range);
        if (speaker.IsNone) return;
        _waiting = true;
        Interlocked.Exchange(ref _request, new Request(speaker));
    }

    private static CharacterId FindSpeaker(WorldSnapshot snapshot, Vector3 focus, float range)
    {
        float nearbySquared = range * range;
        float npcRange = Math.Min(120, range);
        float npcDistance = npcRange * npcRange;
        float playerDistance = nearbySquared;
        CharacterId npc = CharacterId.None, player = CharacterId.None;
        foreach (var actor in snapshot.Characters)
        {
            float distance = Vector3.DistanceSquared(actor.Position, focus);
            if (distance >= nearbySquared) continue;
            if (actor.IsPlayer && actor.InCombat) return CharacterId.None;
            if (!actor.Conscious || actor.InCombat || actor.HostileToPlayer
                || actor.Appearance is null || actor.Appearance.Animal is not null)
                continue;
            if (actor.IsPlayer && distance < playerDistance)
            {
                player = actor.Id;
                playerDistance = distance;
            }
            else if (!actor.IsPlayer && distance < npcDistance)
            {
                npc = actor.Id;
                npcDistance = distance;
            }
        }
        return npc.IsNone ? player : npc;
    }

    internal sealed class Simulation(FirstGreeting greeting, DialogueSystem? dialogue, Action<string> log) : ITickSystem
    {
        public void SlowWorld(World world)
        {
            if (Interlocked.Exchange(ref greeting._request, null) is not { } request)
                return;
            bool said = dialogue?.Say(world, request.Speaker, Greeting, Background) == true;
            Volatile.Write(ref greeting._result, said ? 1 : -1);
            if (said) log("First nearby greeting shown.");
        }
    }
}
