using Game;
using Engine.Graphics;
using UniformType = Silk.NET.OpenGLES.UniformType;

using Comms;

using System;
using System.Reflection;
class ShaderAndMiningTests
{
    static void CheckPredictedPlacement(ComponentMiner miner)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, fields).SetValue(target, value);
        var body = new ComponentBody();
        Set(body, "<StandingOnValue>k__BackingField", 1);
        var creature = new ComponentCreature();
        Set(creature, "<ComponentBody>k__BackingField", body);
        Set(miner, "<ComponentCreature>k__BackingField", creature);
        var audio = new SubsystemAudio();
        Set(audio, "m_subsystemTime", new SubsystemTime());
        Set(miner, "m_subsystemAudio", audio);
        var sounds = (System.Collections.IList)typeof(SubsystemAudio).GetField("m_queuedSounds", fields).GetValue(audio);
        var blocks = typeof(BlocksManager).GetField("m_blocks", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var original = blocks.GetValue(null);
        try
        {
            var block = new DirtBlock { IsCollidable = false, IsPlaceable = false };
            blocks.SetValue(null, new Block[] { null, block });
            var hit = new TerrainRaycastResult { CellFace = new CellFace(2, 10, 3, 4) };
            if (miner.PredictPlace(hit, out _, out _) || miner.PokingPhase != 0 || sounds.Count != 0)
                throw new Exception("Rejected placement produced feedback");
            block.IsPlaceable = true;
            if (!miner.PredictPlace(hit, out var cell, out var value) || cell != new Engine.Point3(2, 11, 3) || value != 1)
                throw new Exception("Invalid predicted placement");
            if (miner.PokingPhase <= 0 || sounds.Count != 1)
                throw new Exception($"Predicted placement: phase={miner.PokingPhase}, sounds={sounds.Count}");
            Console.WriteLine("PASS predicted placement starts swing and queues one sound only on success");
        }
        finally
        {
            blocks.SetValue(null, original);
        }
    }

    public static void Run()
    {
        ComponentMiner miner = new();
        var writer = new Writer();
        MinerNetState.Write(writer, MinerNetState.FromValue(1));
        var values = new bool[1024];
        values[1] = true;
        int calls = 0;
        ComponentMiner.NetworkKnownContentsProvider = () => { calls++; return values; };
        miner.ReadNetworkState(new Reader(writer.GetBytes()), true, true);
        if (calls != 1 || miner.NetworkActiveBlockValue != 1)
            throw new Exception("known contents");
        Console.WriteLine("PASS one provider call, value 1");
        CheckPredictedPlacement(miner);
        // Windows API uses Silk.NET OpenGL ES directly or through ANGLE.
        foreach ((UniformType source, ShaderParameterType target) in new[] {
            (UniformType.Float, ShaderParameterType.Float),
            (UniformType.FloatVec2, ShaderParameterType.Vector2),
            (UniformType.FloatVec3, ShaderParameterType.Vector3),
            (UniformType.FloatVec4, ShaderParameterType.Vector4),
            (UniformType.FloatMat3, ShaderParameterType.Matrix3),
            (UniformType.FloatMat4, ShaderParameterType.Matrix),
            (UniformType.Sampler2D, ShaderParameterType.Texture2D),
            (UniformType.Sampler2DArray, ShaderParameterType.Texture2DArray)
        }) {
            if (GLWrapper.TranslateActiveUniformType(source) != target)
                throw new Exception($"Incorrect uniform mapping for {source}");
        }
        try {
            GLWrapper.TranslateActiveUniformType((UniformType)0);
            throw new Exception("Unsupported uniform accepted");
        }
        catch (InvalidOperationException) { }
        Console.WriteLine("PASS OpenGL ES shader type bindings and unsupported type rejection");
    }
}
