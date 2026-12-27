using System;
using Engine;

namespace Game;

public static class EffectSites {
    public static void BlockDebris(SubsystemNetworkEvents events, Vector3 position, int value, float scale) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.BlockDebris,
            Position = position,
            Value = value,
            Scale = scale
        };
        Send(events, ev, position);
    }

    public static void RawDebris(SubsystemNetworkEvents events, Vector3 position, float strength, float scale, Color color, int textureSlot) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.RawDebris,
            Position = position,
            Strength = strength,
            Scale = scale,
            Color = color,
            TextureSlot = (byte)textureSlot
        };
        Send(events, ev, position);
    }

    public static void BurntDebris(SubsystemNetworkEvents events, Vector3 position) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.BurntDebris,
            Position = position
        };
        Send(events, ev, position);
    }

    public static void Splash(SubsystemNetworkEvents events, Vector3 position, bool big, bool magma) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.Splash,
            Position = position,
            Big = big,
            Magma = magma
        };
        Send(events, ev, position);
    }

    public static void HitValue(SubsystemNetworkEvents events, Vector3 position, Vector3 direction, Color color, string text) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.HitValue,
            Position = position,
            Direction = direction,
            Color = color,
            Text = text
        };
        Send(events, ev, position);
    }

    public static void Leaves(SubsystemNetworkEvents events, Point3 cell, int count, bool fadeIn, bool createFallenLeaves, int value) {
        Vector3 position = new Vector3((float)cell.X + 0.5f, (float)cell.Y + 0.5f, (float)cell.Z + 0.5f);
        EffectEvent ev = new EffectEvent {
            Type = EffectType.Leaves,
            Cell = cell,
            Count = (byte)Math.Clamp(count, 0, 255),
            Falling = fadeIn,
            Shaken = createFallenLeaves,
            Value = value,
            Position = position
        };
        Send(events, ev, position);
    }

    public static void Paint(SubsystemNetworkEvents events, Vector3 position, Vector3 direction, Color color) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.Paint,
            Position = position,
            Direction = direction,
            Color = color
        };
        Send(events, ev, position);
    }

    public static void GunSmoke(SubsystemNetworkEvents events, Vector3 position, Vector3 direction) {
        EffectEvent ev = new EffectEvent {
            Type = EffectType.GunSmoke,
            Position = position,
            Direction = direction
        };
        Send(events, ev, position);
    }

    public static void Fuse(SubsystemNetworkEvents events, Point3 cell, bool started) {
        Vector3 position = new Vector3((float)cell.X + 0.5f, (float)cell.Y + 0.5f, (float)cell.Z + 0.5f);
        EffectEvent ev = new EffectEvent {
            Type = EffectType.Fuse,
            Cell = cell,
            Started = started,
            Position = position
        };
        Send(events, ev, position);
    }

    public static void Emitter(SubsystemNetworkEvents events, int netId, byte emitterKind, float scale, float strength, bool started, Vector3 position) {
        if (netId != 0) {
            EffectEvent ev = new EffectEvent {
                Type = EffectType.EntityEmitter,
                NetId = netId,
                EmitterKind = emitterKind,
                Scale = scale,
                Strength = strength,
                Started = started,
                Position = position
            };
            Send(events, ev, position);
        }
    }

    public static void CreatureOrder(SubsystemNetworkEvents events, int netId, byte orders, Vector3 position) {
        if (netId != 0) {
            EffectEvent ev = new EffectEvent {
                Type = EffectType.CreatureOrder,
                NetId = netId,
                Orders = orders,
                Position = position
            };
            Send(events, ev, position);
        }
    }

    public static void Send(SubsystemNetworkEvents events, EffectEvent ev) {
        Send(events, ev, ev.Position);
    }

    public static void Send(SubsystemNetworkEvents events, EffectEvent ev, Vector3 position) {
        if (events != null && events.IsCapturing) {
            float range = EffectRanges.For(ev);
            events.Send(ev, position, range);
        }
    }

    public static bool Show(EffectEvent ev, SubsystemTerrain terrain, SubsystemParticles particles) {
        if (terrain == null || particles == null) {
            return false;
        }
        switch (ev.Type) {
        case EffectType.BlockDebris: {
            int num = Terrain.ExtractContents(ev.Value);
            if (num >= BlocksManager.Blocks.Length) {
                return false;
            }
            ParticleSystemBase particleSystem = BlocksManager.Blocks[num].CreateDebrisParticleSystem(terrain, ev.Position, ev.Value, ev.Scale);
            particles.AddParticleSystem(particleSystem);
            return true;
        }
        case EffectType.RawDebris:
            particles.AddParticleSystem(new BlockDebrisParticleSystem(terrain, ev.Position, ev.Strength, ev.Scale, ev.Color, ev.TextureSlot));
            return true;
        case EffectType.BurntDebris:
            particles.AddParticleSystem(new BurntDebrisParticleSystem(terrain, ev.Position));
            return true;
        case EffectType.Splash:
            if (!ev.Magma) {
                particles.AddParticleSystem(new WaterSplashParticleSystem(terrain, ev.Position, ev.Big));
            }
            else {
                particles.AddParticleSystem(new MagmaSplashParticleSystem(terrain, ev.Position, ev.Big));
            }
            return true;
        case EffectType.HitValue:
            particles.AddParticleSystem(new HitValueParticleSystem(ev.Position, ev.Direction, ev.Color, ev.Text ?? string.Empty));
            return true;
        case EffectType.Leaves:
            if (ev.Count == 0 || !ComponentInventoryBase.IsValidNetworkValue(ev.Value)) {
                return false;
            }
            particles.AddParticleSystem(new LeavesParticleSystem(terrain, ev.Cell, ev.Count, ev.Falling, ev.Shaken, ev.Value));
            return true;
        case EffectType.Paint:
            particles.AddParticleSystem(new PaintParticleSystem(terrain, ev.Position, ev.Direction, ev.Color));
            return true;
        case EffectType.GunSmoke:
            particles.AddParticleSystem(new GunSmokeParticleSystem(terrain, ev.Position, ev.Direction));
            return true;
        default:
            return false;
        }
    }
}
