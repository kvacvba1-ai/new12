// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Goobstation.Shared._Wormix.Fireworks;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._Wormix.Fireworks;

/// <summary>
/// Authoritative activation handling and staged, positional firework audio.
/// Fireworks are decorative and never create damaging explosions.
/// </summary>
public sealed partial class WormixFireworkSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly SoundSpecifier FuseSound = new SoundPathSpecifier(
        "/Audio/Items/Flare/flare_burn.ogg",
        AudioParams.Default.WithVolume(-8f));

    private static readonly SoundSpecifier FlightSound = new SoundCollectionSpecifier(
        "WormixFireworkLaunch",
        AudioParams.Default.WithVolume(-4f).WithVariation(0.06f));

    private static readonly SoundSpecifier BurstSound = new SoundCollectionSpecifier(
        "WormixFireworkBurst",
        AudioParams.Default.WithVolume(-8f).WithVariation(0.08f));

    private static readonly SoundSpecifier CrackleSound = new SoundCollectionSpecifier(
        "WormixFireworkCrackle",
        AudioParams.Default.WithVolume(-14f).WithVariation(0.08f));

    private static readonly SoundSpecifier GoatBurstSound = new SoundCollectionSpecifier(
        "WormixFireworkBurst",
        AudioParams.Default.WithVolume(-14f).WithVariation(0.08f));

    private static readonly SoundSpecifier KingSequenceSound = new SoundPathSpecifier(
        "/Audio/_Wormix/Fireworks/king_battery_sequence.ogg",
        AudioParams.Default.WithVolume(-17f));

    private static readonly SoundSpecifier GoatVolleySound = new SoundPathSpecifier(
        "/Audio/_Wormix/Fireworks/goat_battery_volley.ogg",
        AudioParams.Default.WithVolume(-16f));

    private readonly List<ScheduledSound> _scheduledSounds = new();
    private int _nextSeed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WormixFireworkComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WormixFireworkComponent, ActivateInWorldEvent>(OnActivateInWorld);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        for (var i = 0; i < _scheduledSounds.Count;)
        {
            var scheduled = _scheduledSounds[i];
            if (scheduled.PlayAt > now)
            {
                i++;
                continue;
            }

            _audio.PlayPvs(scheduled.Sound, scheduled.Coordinates);
            _scheduledSounds.RemoveAt(i);
        }
    }

    private void OnUseInHand(EntityUid uid, WormixFireworkComponent component, UseInHandEvent args)
    {
        args.Handled = true;
        StartFirework(uid, component);
    }

    private void OnActivateInWorld(EntityUid uid, WormixFireworkComponent component, ActivateInWorldEvent args)
    {
        args.Handled = true;
        StartFirework(uid, component);
    }

    private void StartFirework(EntityUid uid, WormixFireworkComponent component)
    {
        // Use-in-hand and world activation share one path. The component guard
        // prevents one input from scheduling two shows before QueueDel is flushed.
        if (component.Launched || Deleted(uid))
            return;

        component.Launched = true;

        var fuseDuration = Math.Clamp(component.FuseDuration, 1f, WormixFireworkComponent.DefaultFuseDuration);
        var mapCoordinates = _transform.GetMapCoordinates(uid);
        var audioCoordinates = _transform.ToCoordinates(mapCoordinates);
        var seed = ++_nextSeed;

        _audio.PlayPvs(FuseSound, audioCoordinates);

        // These quiet variations are spaced across the fuse rather than stacked together.
        for (var i = 1; i <= 2; i++)
            ScheduleSound(fuseDuration * i / 3f, audioCoordinates, CrackleSound);

        var flightDuration = WormixFireworkComponent.FlightDuration;
        var burstAt = fuseDuration + flightDuration;

        if (component.Style == WormixFireworkStyle.KingOfFire)
        {
            // The long recording is a quiet bed; each rocket still gets its own synced launch and burst.
            ScheduleSound(fuseDuration, audioCoordinates, KingSequenceSound);

            for (var shot = 0; shot < 13; shot++)
            {
                var launchAt = fuseDuration + shot * 1.12f;
                var shotBurstAt = launchAt + flightDuration;

                ScheduleSound(launchAt, audioCoordinates, FlightSound);
                ScheduleSound(shotBurstAt, audioCoordinates, BurstSound);

                // Keep longer hiss recordings from piling up on every shot.
                if (shot % 2 == 0)
                    ScheduleSound(shotBurstAt + 0.28f, audioCoordinates, CrackleSound);
            }
        }
        else if (component.Style == WormixFireworkStyle.DevilGoat)
        {
            // Four six-rocket volleys. The supplied volley recording adds a soft continuous layer.
            for (var volley = 0; volley < 4; volley++)
            {
                var volleyAt = fuseDuration + volley * 3.35f;
                ScheduleSound(volleyAt, audioCoordinates, GoatVolleySound);

                // One whistle introduces the volley; the six burst cues match the six visible shells.
                ScheduleSound(volleyAt, audioCoordinates, FlightSound);

                for (var shot = 0; shot < 6; shot++)
                {
                    var shotBurstAt = volleyAt + flightDuration + shot * 0.085f;
                    ScheduleSound(shotBurstAt, audioCoordinates, GoatBurstSound);
                }

                var finalBurstAt = volleyAt + flightDuration + 5 * 0.085f;
                ScheduleSound(finalBurstAt + 0.32f, audioCoordinates, CrackleSound);
            }
        }
        else
        {
            ScheduleSound(fuseDuration, audioCoordinates, FlightSound);
            ScheduleSound(burstAt, audioCoordinates, BurstSound);

            // The after-crackle follows the initial visual fragment breakup.
            ScheduleSound(burstAt + 0.28f, audioCoordinates, CrackleSound);

            switch (component.Style)
            {
                case WormixFireworkStyle.RainbowPeony:
                    // The client renders the second and third colour waves at these exact offsets.
                    ScheduleSound(burstAt + 0.52f, audioCoordinates, BurstSound);
                    ScheduleSound(burstAt + 1.04f, audioCoordinates, BurstSound);
                    break;

                case WormixFireworkStyle.CracklingCrown:
                    // Three visible crowns are staggered by 0.62 seconds.
                    ScheduleSound(burstAt + 0.62f, audioCoordinates, BurstSound);
                    ScheduleSound(burstAt + 1.24f, audioCoordinates, BurstSound);
                    ScheduleSound(burstAt + 1.02f, audioCoordinates, CrackleSound);
                    break;

                case WormixFireworkStyle.SilverRain:
                    // The second silver shower starts 0.68 seconds after the first.
                    ScheduleSound(burstAt + 0.68f, audioCoordinates, BurstSound);
                    break;
            }
        }

        RaiseNetworkEvent(
            new WormixFireworkLaunchedEvent(mapCoordinates, component.Style, fuseDuration, seed),
            Filter.Pvs(mapCoordinates));

        // Audio and visuals are detached from the item before it is consumed.
        QueueDel(uid);
    }

    private void ScheduleSound(float delay, EntityCoordinates coordinates, SoundSpecifier sound)
    {
        _scheduledSounds.Add(new ScheduledSound(
            _timing.CurTime + TimeSpan.FromSeconds(delay),
            coordinates,
            sound));
    }

    private readonly record struct ScheduledSound(
        TimeSpan PlayAt,
        EntityCoordinates Coordinates,
        SoundSpecifier Sound);
}
