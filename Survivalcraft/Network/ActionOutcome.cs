namespace Game;

public enum ActionOutcome : byte {
    None,
    Used,
    Interacted,
    Placed,
    Dug,
    Hit,
    Missed,
    Dropped,
    Picked,
    Moved,
    Edited,
    Built,
    Slept,
    WorldChanged,
    Refused,
    AimStart,
    AimEnd,
    Mount,
    Dismount,
    CreativeWeather,
    FurnitureSet
}
