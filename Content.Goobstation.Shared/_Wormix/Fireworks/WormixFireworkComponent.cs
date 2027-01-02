// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._Wormix.Fireworks;

/// <summary>
/// Visual style used by a single-use decorative firework.
/// </summary>
[Serializable, NetSerializable]
public enum WormixFireworkStyle : byte
{
    RedPeony,
    BlueChrysanthemum,
    GoldenWillow,
    RainbowPeony,
    CracklingCrown,
    Kaleidoscope,
    SilverRain,
    CometFan,
    Ring,
    Palm,
    KingOfFire,
    DevilGoat,
}

/// <summary>
/// A one-use firework. The server consumes the item and asks nearby clients
/// to render the selected decorative sky effect.
/// </summary>
[RegisterComponent]
public sealed partial class WormixFireworkComponent : Component
{
    public const float DefaultFuseDuration = 10f;

    // Matches the 1.704-second launch recording so the audio ends at the visual burst.
    public const float FlightDuration = 1.704f;

    [DataField(required: true)]
    public WormixFireworkStyle Style = WormixFireworkStyle.RedPeony;

    /// <summary>
    /// Time between ignition and launch. Kept in the prototype so different
    /// fireworks can use different fuses; server-side validation caps it at ten seconds.
    /// </summary>
    [DataField]
    public float FuseDuration = DefaultFuseDuration;

    /// <summary>
    /// Server-side guard against two activation paths consuming the same item twice.
    /// </summary>
    public bool Launched;
}
