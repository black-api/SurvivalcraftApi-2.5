using System.Collections.Generic;
using Engine;
using GameEntitySystem;

namespace Game;

public sealed class NetworkEmitter : ParticleSystemBase {
    private readonly ParticleSystemBase m_inner;

    private readonly Entity m_entity;

    private Dictionary<long, NetworkEmitter> m_emitters;

    private long m_key;

    public byte Kind { get; private set; }

    public bool IsFinished { get; private set; }

    internal NetworkEmitter(ParticleSystemBase inner, Entity entity, byte kind) {
        m_inner = inner;
        m_entity = entity;
        Kind = kind;
    }

    public void Stop() {
        ParticleSystemBase inner = m_inner;
        if (!(inner is PukeParticleSystem pukeParticleSystem)) {
            if (!(inner is ShapeshiftParticleSystem shapeshiftParticleSystem)) {
                if (inner is WhalePlumeParticleSystem whalePlumeParticleSystem) {
                    whalePlumeParticleSystem.IsStopped = true;
                }
            }
            else {
                shapeshiftParticleSystem.Stopped = true;
            }
        }
        else {
            pukeParticleSystem.IsStopped = true;
        }
    }

    public override void OnAdded() {
        m_inner.SubsystemParticles = SubsystemParticles;
        m_inner.OnAdded();
    }

    public override void OnRemoved() {
        m_inner.OnRemoved();
        m_inner.SubsystemParticles = null;
    }

    public override bool Simulate(float dt) {
        if (m_entity.IsAddedToProject) {
            Follow();
        }
        else {
            Stop();
        }
        if (!m_inner.Simulate(dt)) {
            return false;
        }
        IsFinished = true;
        if (m_emitters != null && m_emitters.TryGetValue(m_key, out var value) && value == this) {
            m_emitters.Remove(m_key);
        }
        m_emitters = null;
        return true;
    }

    public override void Draw(Camera camera) {
        m_inner.Draw(camera);
    }

    private void Follow() {
        ComponentBody componentBody = m_entity.FindComponent<ComponentBody>();
        if (componentBody == null) {
            return;
        }
        ParticleSystemBase inner = m_inner;
        if (!(inner is PukeParticleSystem pukeParticleSystem)) {
            if (!(inner is ShapeshiftParticleSystem shapeshiftParticleSystem)) {
                if (inner is WhalePlumeParticleSystem whalePlumeParticleSystem) {
                    whalePlumeParticleSystem.Position = componentBody.Position + new Vector3(0f, 0.8f * componentBody.BoxSize.Y, 0f);
                }
            }
            else {
                shapeshiftParticleSystem.BoundingBox = componentBody.BoundingBox;
            }
            return;
        }
        ComponentCreatureModel componentCreatureModel = m_entity.FindComponent<ComponentCreatureModel>();
        if (componentCreatureModel != null) {
            Vector3 upVector = componentCreatureModel.EyeRotation.GetUpVector();
            Vector3 forwardVector = componentCreatureModel.EyeRotation.GetForwardVector();
            pukeParticleSystem.Position = componentCreatureModel.EyePosition - 0.08f * upVector + 0.3f * forwardVector;
            pukeParticleSystem.Direction = Vector3.Normalize(forwardVector + 0.5f * upVector);
        }
    }

    public static void StopAll(Dictionary<long, NetworkEmitter> emitters) {
        foreach (NetworkEmitter value in emitters.Values) {
            value.Stop();
            value.m_emitters = null;
        }
        emitters.Clear();
    }

    public static void Apply(Dictionary<long, NetworkEmitter> emitters, EffectEvent ev, Entity entity, SubsystemTerrain terrain, SubsystemParticles particles) {
        byte emitterKind = ev.EmitterKind;
        bool started = ev.Started;
        long key = ((long)ev.NetId << 8) | emitterKind;
        if (emitters.TryGetValue(key, out var value)) {
            if (!value.IsFinished) {
                value.Stop();
                if (!started) {
                    return;
                }
            }
            emitters.Remove(key);
        }
        if (started && entity != null && terrain != null && particles != null && entity.IsAddedToProject && emitters.Count < 64) {
            NetworkEmitter networkEmitter = new NetworkEmitter(emitterKind switch {
                0 => (ParticleSystemBase)new PukeParticleSystem(terrain),
                1 => new ShapeshiftParticleSystem(),
                _ => new WhalePlumeParticleSystem(terrain, ev.Scale, ev.Strength),
            }, entity, emitterKind);
            networkEmitter.Follow();
            networkEmitter.m_emitters = emitters;
            networkEmitter.m_key = key;
            NetworkEmitter particleSystem = (emitters[key] = networkEmitter);
            particles.AddParticleSystem(particleSystem);
        }
    }
}
