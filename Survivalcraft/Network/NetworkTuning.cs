using System;

namespace Game;

public static class NetworkTuning {
    public const int LanClientBytesPerSecond = 2097152;

    public const int InternetClientBytesPerSecond = 262144;

    public const int ListenUploadBytesPerSecond = 1048576;

    public const double ListenUploadBurstSeconds = 0.25;

    public const double BucketSeconds = 0.25;

    public const int MinWindowPackets = 16;

    public const int MaxWindowPackets = 256;

    public const double WindowPingSlack = 0.15;

    public const int PacketOverheadBytes = 45;

    public const int MaxCapturesPerTick = 16;

    public const int ChunkCacheSize = 64;

    public const double CaptureRetrySeconds = 5.0;

    public const double ServerEndpointPacketsRate = 2500.0;

    public const double ServerEndpointPacketsBurst = 5000.0;

    public const double ServerEndpointBytesRate = 2621440.0;

    public const double ServerEndpointBytesBurst = 4194304.0;

    public const int MaxHeldBytesFromServer = 20971520;

    public const double MaxHeldDrainGap = 1.0;

    public const double RefusalsPerAddressPerSecond = 1.0;

    public const double RefusalsPerAddressBurst = 8.0;

    public const int MaxRefusalAddresses = 1024;

    public const double RefusalAddressesPrunePeriod = 1.0;

    public const int MinRequestedRadius = 64;

    public const int MaxRequestedRadius = 256;

    public const int MaxTerrainRadiusDesktop = 256;

    public const int MaxTerrainRadiusMobile = 192;

    public const int DefaultJoinedViewDistance = 128;

    public const int MaxTerrainRadius32Bit = 128;

    public const int MaxPlayersDesktopHost = 32;

    public const int MaxPlayersMobileHost = 8;

    public const int KeepMargin = 16;

    public const int LocationMargin = 8;

    public const float LocationMoveThreshold = 8f;

    public const float ViewBias = 24f;

    public const float NearDistance = 32f;

    public const float ResortDistance = 8f;

    public const float ResortAngleDegrees = 45f;

    public const float RemoteSimulationRadius = 64f;

    public const float SpawnTerrainRadius = 64f;

    public const int RemoteLocationIndexBase = 1000;

    public const int MaxTerrainSlots = 64;

    public const int MaxEntriesPerChunkFlush = 1500;

    public const int MaxChangesWhileInFlight = 2560;

    public const int MaxInFlightChangesTotal = 196608;

    public const double InFlightGraceSeconds = 2.0;

    public const double InFlightGracePingFactor = 2.0;

    public const int MaxCellChangesBodyBytes = 49152;

    public const int ChunkPartBytes = 61440;

    public const int MaxChunkParts = 100;

    public const int MaxChunkPayloadBytes = 6144000;

    public const int MaxCellDataPerChunk = 4096;

    public const int MaxGroupsPerBatch = 1024;

    public const int MaxCellsPerGroup = 4096;

    public const int MaxCellDataPerBatch = 1024;

    public const int MaxUnloadsPerBatch = 1024;

    public const int MaxDesignUpdatesPerBatch = 64;

    public const int MaxSignLineChars = 16;

    public const int MaxSignUrlChars = 256;

    public const int MaxTerrainCheckEntries = 64;

    public const int ChunkDataMessageMaxSize = 65000;

    public const int CellChangesMessageMaxSize = 65000;

    public const int SnapshotPartMessageMaxSize = 16400;

    public const float ClientChunksFactor = 1.25f;

    public const int ClientChunksMargin = 16;

    public const int MaxIncompleteChunks = 8;

    public const int MaxIncompleteChunkBytes = 12582912;

    public const double ChunkPartsTimeout = 30.0;

    public const int MaxBufferedPerChunk = 4096;

    public const int MaxBufferedTotal = 262144;

    public const int MaxBufferedCellData = 8192;

    public const int MaxStoredCellData = 16384;

    public const int MaxPendingDecodes = 32;

    public const int MaxPendingDecodeBytes = 16777216;

    public const int FarChunkMargin = 128;

    public const int MaxFarChunks = 16;

    public const double UnloadRecordSeconds = 60.0;

    public const double TerrainSettingsPerSecond = 1.0;

    public const double ClientStatesPerSecond = 10.0;

    public const double TerrainCheckPeriod = 5.0;

    public const double TerrainCheckMargin = 0.5;

    public const int SnapshotPartSize = 16384;

    public const int MaxSnapshotDeflatedBytes = 16777216;

    public const int MaxSnapshotInflatedBytes = 25165824;

    public const int MaxSnapshotParts = 1312;

    public const int MaxWorldNameChars = 128;

    public const int MaxSeedStringChars = 64;

    public const int MaxSerializationVersionChars = 16;

    public const int MaxSnapshotMagnets = 64;

    public const double JoinProgressTimeout = 30.0;

    public const double JoinTotalTimeout = 180.0;

    public const double SuspendedTimeout = 60.0;

    public const int MaxSuspendedQueueBytes = 8388608;

    public const double HostBackgroundGrace = 60.0;

    public const int MaxHostGraceSeconds = 600;

    public const double HostGraceClientMargin = 2.0;

    public const int HostStateCopies = 3;

    public const int MaxBans = 1024;

    public const int MaxAccessFileBytes = 1048576;

    public const int BanShortMinutes = 60;

    public const int BanLongMinutes = 1440;

    public const double AutoReconnectInterval = 4.0;

    public const double AutoReconnectJitter = 2.0;

    public const double AutoReconnectWindow = 60.0;

    public const double AutoReconnectRestartWindow = 180.0;

    public const int MaxAutoReconnects = 3;

    public const double AutoReconnectPeriod = 600.0;

    public const int MaxConnectAttemptsPerMinute = 20;

    public const int MaxBlocksTextureBytes = 4718592;

    public const double ConnectionPingWarning = 0.25;

    public const double ConnectionStallWarning = 1.5;

    public const double ConnectionProblemTime = 5.0;

    public const double HostPingWarning = 0.5;

    public const double FurnitureSetRequestsPerSecond = 2.0;

    public const double FurnitureSetRequestsBurst = 5.0;

    public const int MaxFurnitureSetsOnWire = 256;

    public const int MaxFurnitureSetImportedFromChars = 128;

    public const int MaxLanServices = 32;

    public const int MaxLanServiceInstances = 64;

    public const double LanServiceResolveTimeout = 5.0;

    public const double LanEndpointSilence = 60.0;

    public const double LanEndpointSlowPeriod = 10.0;

    public const double LanServiceRetryPeriod = 10.0;

    public const double LanDenialSettle = 2.0;

    public const double LanBrowseRestartPeriod = 10.0;

    public const double LanHeardForget = 600.0;

    public const double TimeSyncRate = 2.0;

    public const double ClockJumpThreshold = 1.0;

    public const double ClockSlewFraction = 0.1;

    public const double TimeOfYearResolution = 0.0001;

    public const double TotalElapsedOffsetThreshold = 0.01;

    public const float AreaReadyRadius = 16f;

    public const bool MovementChecksEnabled = true;

    public const double BodyStateRate = 20.0;

    public const double ChaseTime = 0.05;

    public const double MinChaseInterval = 0.025;

    public const double MaxChaseInterval = 0.25;

    public const double ChaseConsumeSlack = 0.01;

    public const double StallGraceSeconds = 0.5;

    public const double MaxStallGraceSeconds = 3.0;

    public const double CatchUpGraceMinInterval = 3.0;

    public const float ObservedJumpRise = 0.6f;

    public const float ApexSlack = 1f;

    public const float ContactProbeDistance = 0.02f;

    public const float BodyPushProbeDistance = 0.1f;

    public const float BodyPushRestitution = 0.5f;

    public const double ChasePushForwardPeriod = 0.1;

    public const float MirroredFloorProbeDistance = 0.5f;

    public const int MaxQueuedBodyStates = 8;

    public const int CatchUpQueueLength = 3;

    public const double InputStallSeconds = 0.25;

    public const float CorrectionHorizontalTolerance = 0.5f;

    public const float CorrectionVerticalTolerance = 1f;

    public const int CorrectionConsecutiveStates = 3;

    public const double CorrectionPersistSeconds = 0.25;

    public const float CorrectionImmediateDistance = 4f;

    public const double MinCorrectionInterval = 0.25;

    public const float SpeedCapFactor = 1.5f;

    public const float SpeedCapSlack = 2f;

    public const float ImpulseAllowanceFactor = 2f;

    public const float FlowSpeedAllowance = 2f;

    public const double ImpulseGraceSeconds = 2.0;

    public const float MinForwardedImpulse = 0.01f;

    public const double FlyCheckSeconds = 1.0;

    public const double FlyCheckWindow = 0.5;

    public const float FlyCheckGravity = 5f;

    public const float FlyCheckTerminalSpeed = 15f;

    public const float ClientSnapDistance = 2f;

    public const double ClientSmoothSeconds = 0.2;

    public const double ViolationLogPeriod = 1.0;

    public const float MaxBodyStateSpeed = 50f;

    public const float MaxImpulse = 100f;

    public const float MaxShaking = 100f;

    public const float MaxStunTime = 10f;

    public const double BodyStatesPerSecond = 30.0;

    public const double BodyStatesBurst = 40.0;

    public const double RespawnRequestsPerSecond = 2.0;

    public const double RespawnDelaySeconds = 1.5;

    public const double RemoteSpawnTerrainTimeout = 30.0;

    public const float SpawnStateProgressStep = 0.05f;

    public const double PlayerSetupTimeout = 600.0;

    public const int MaxCauseOfDeathChars = 64;

    public const double HudStateRate = 10.0;

    public const int MaxPlayerTextChars = 256;

    public const int MaxPlayerTextsPerSecond = 4;

    public const double PlayerListPeriod = 2.0;

    public const int MaxRosterEntries = 64;

    public const int MaxSkinNameChars = 16;

    public const int MaxPlayerRecords = 1024;

    public const double InterestPassPeriod = 0.25;

    public const float PlayerRelevanceMax = 160f;

    public const float RelevanceHysteresis = 16f;

    public const double RestSnapshotInterval = 0.5;

    public const int SnapshotBytesPerTick = 1024;

    public const double InterpolationDelay = 0.1;

    public const double MaxExtrapolationSeconds = 0.25;

    public const float InterpolationSnapDistance = 4f;

    public const int InterpolatorSamples = 24;

    public const double InterpolatorHistorySeconds = 1.0;

    public const int MaxClientEntities = 512;

    public const int MaxClientEntitiesMobile = 128;

    public const float NearBodySnapshotRadius = 16f;

    public const float MidBodySnapshotRadius = 40f;

    public const double NearBodySnapshotInterval = 0.05;

    public const double MidBodySnapshotInterval = 0.1;

    public const double FarBodySnapshotInterval = 0.2;

    public const int MaxNetId = 268435455;

    public const double NetIdWarningFraction = 0.9;

    public const int MaxSpawnsPerMessage = 16;

    public const int MaxDespawnsPerMessage = 64;

    public const int MaxStatesPerMessage = 64;

    public const int MaxSnapshotEntries = 32;

    public const int MaxComponentStatesPerEntity = 8;

    public const int MaxComponentStateBytes = 256;

    public const int MaxClothesPerSlot = 8;

    public const int EntitySpawnMessageMaxSize = 4096;

    public const int EntityDespawnMessageMaxSize = 512;

    public const int EntityStateMessageMaxSize = 4096;

    public const int EntitySnapshotMessageMaxSize = 959;

    public const float SnapshotLookXRangeDegrees = 140f;

    public const float SnapshotLookYRangeDegrees = 82f;

    public const int MaxSnapshotAnchorCoordinate = 1048576;

    public const double TerrainStatsPeriod = 1.0;

    public const bool ActionChecksEnabled = true;

    public const float MaxCreativeReach = 10f;

    public const double PredictionTimeout = 10.0;

    public const int MaxPendingPredictions = 256;

    public const int MaxActionSounds = 8;

    public const int MaxSoundNameChars = 64;

    public const float MaxSoundVolume = 2f;

    public const float MaxSoundMinDistance = 100f;

    public const float MinDirectionLength = 0.5f;

    public const float MaxDirectionLength = 2f;

    public const int MaxActionCellCoordinate = 1000000;

    public const int MaxEditDataChars = 512;

    public const int MaxFurnitureOps = 1024;

    public const int FurnitureBuildRequestMaxSize = 32768;

    public const int MaxBlockEditBytes = 2048;

    public const int OpenFurnitureBuildMessageMaxSize = 32768;

    public const double ReceiveGapWindow = 1.0;

    public const int MaxReceiveGapSamples = 64;

    public const double DigMessagesPerSecond = 20.0;

    public const double DigMessagesBurst = 40.0;

    public const double ActionRequestsPerSecond = 10.0;

    public const double ActionRequestsBurst = 20.0;

    public const double InventoryRequestsPerSecond = 30.0;

    public const double InventoryRequestsBurst = 60.0;

    public const double EditRequestsPerSecond = 2.0;

    public const double EditRequestsBurst = 5.0;

    public const double FurnitureBuildsPerSecond = 0.2;

    public const double FurnitureBuildsBurst = 3.0;

    public const double WorldRequestsPerSecond = 5.0;

    public const double WorldRequestsBurst = 10.0;

    public const double StateRequestsPerSecond = 30.0;

    public const double StateRequestsBurst = 60.0;

    public const double SleepRequestsPerSecond = 2.0;

    public const double SleepRequestsBurst = 4.0;

    public const double UiClosedPerSecond = 10.0;

    public const double UiClosedBurst = 20.0;

    public const int MaxInventorySlots = 32;

    public const int MaxSlotItemCount = 9999;

    public const int FurnaceProgressSteps = 64;

    public const float MaxFurnaceHeatLevel = 10000f;

    public const int MaxBlockEntityCoordinateXZ = 1000000;

    public const float PickableRelevanceRadius = 48f;

    public const int MaxClientPickables = 1024;

    public const int MaxPickablesPerMessage = 64;

    public const int PickableMessageMaxSize = 8192;

    public const int PickableRemoveMessageMaxSize = 1024;

    public const float PickableSettleSpeed = 0.1f;

    public const double PickableSettleSeconds = 0.25;

    public const float PickableVelocityJump = 1f;

    public const float CreatureBandInside = 4f;

    public const float CreatureBandOutside = 4f;

    public const float CreatureEnterRadius = 56f;

    public const float CreatureLeaveRadius = 64f;

    public const float OtherBodyEnterRadius = 96f;

    public const float OtherBodyLeaveRadius = 112f;

    public const int MaxMountedChainDepth = 2;

    public const float ReachMaxPing = 0.5f;

    public const double TargetHistorySeconds = 1.0;

    public const int TargetHistorySamples = 24;

    public const float TargetStepRadius = 0.25f;

    public const int DigProgressSteps = 8;

    public const float OnFireExpirySlack = 1f;

    public const int LocomotionOrderSteps = 8;

    public const float ProjectileEnterRadius = 64f;

    public const float ProjectileLeaveRadius = 80f;

    public const int MaxClientProjectiles = 256;

    public const int MaxProjectilesPerMessage = 64;

    public const float ProjectileVelocityJump = 1f;

    internal const float ProjectileBodyHitPause = 0.15f;

    internal const float ProjectileBodyHitPauseMargin = 0.1f;

    internal const float ProjectileBodyHitPauseMax = 1f;

    internal const int ProjectileCatchUpSteps = 64;

    public const float MaxProjectileSpeed = 160f;

    internal const float MaxProjectileAngularSpeed = 100f;

    internal const float MaxProjectileTrailOffset = 2f;

    internal const int MaxProjectileTrailParticles = 64;

    internal const float MinProjectileTrailSize = 0.01f;

    internal const float MaxProjectileTrailSize = 4f;

    public const double AimRayRate = 20.0;

    public const double AimRayBucket = 40.0;

    public const double AimStopSlack = 0.5;

    public const double MaxAimSecondsThrowable = 10.0;

    public const int EffectsBytesPerTick = 1200;

    public const double EffectsMaxAge = 1.0;

    public const float ExplosionMaxAgePingAllowance = 1f;

    public const int MaxClientEffectsPerTick = 320;

    public const int ClientReceiveBurstTicks = 5;

    public const float MaxSoundEffectRange = 256f;

    public const int MaxEffectsPerBatch = 128;

    public const int MaxLeavesParticles = 16;

    public const float ParticleEffectRange = 48f;

    public const float PaintEffectRange = 16f;

    public const float HitValueEffectRange = 32f;

    public const float FireworksEffectRange = 300f;

    public const float GunSmokeEffectRange = 512f;

    public const double CreatureOrderPeriod = 0.5;

    public const double CreatureOrderHold = 0.75;

    public const int MaxClientEmitters = 64;

    public const float ExplosionMinRange = 64f;

    public const float ExplosionMaxRange = 300f;

    public const int MaxExplosionSources = 64;

    public const float MaxExplosionPressure = 10000f;

    public const float ExplosionCloudMinFraction = 0.25f;

    public const float ExplosionCloudMaxOversize = 1.25f;

    public const float ExplosionFallbackMaxRadius = 6f;

    public const int MaxExplosionsPerTick = 2;

    public const int ExplosionDryRunMaxPoints = 100000;

    public const int ExplosionDryRunPointsPerSecond = 400000;

    public const int MaxDisplayStatesPerMessage = 256;

    public const int DisplayStatesBytesPerTick = 2048;

    public const double PendingDisplayStateSeconds = 10.0;

    public const int MaxPendingDisplayStates = 4096;

    public const int MaxWaitingDisplayStates = 262144;

    public const int MaxMovingBlockSets = 64;

    public const int MaxMovingBlocksPerSet = 512;

    public const int MaxMovingBlockTextChars = 64;

    public const float MaxMovingBlockAcceleration = 50f;

    public const int MovingBlockSetAddMaxBytes = 5698;

    public const double MovingBlockLagSlack = 0.25;

    public const double WeatherPeriod = 10.0;

    public const float WeatherMaxIntensity = 1f;

    public const float WeatherMinRampTime = 0.001f;

    public const float WeatherMaxRampTime = 1000000f;

    public const float WeatherSnapThreshold = 0.05f;

    public const int FastForwardFrameRateBound = 60;

    public const float FastForwardMaxRate = 60f;

    public const double FastForwardRateWindow = 1.0;

    public const float FastForwardRateTolerance = 0.25f;

    public static readonly int MaxConcurrentCompressions = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);

    public static readonly int MaxTerrainRadius = GetMaxTerrainRadius(ConnectRequestData.IsMobileClient ? 192 : 256, Environment.Is64BitProcess);

    public static readonly int MaxPlayersHost = (ConnectRequestData.IsMobileClient ? 8 : 32);

    internal static readonly int[] MaxJoinedViewDistanceChoices = new int[5] { 64, 96, 128, 192, 256 };

    public static int GetMaxTerrainRadius(int requested, bool is64Bit) {
        if (!is64Bit) {
            return Math.Min(requested, 128);
        }
        return requested;
    }
}
