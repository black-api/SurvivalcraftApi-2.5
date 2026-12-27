namespace Game;

public enum ActionRefusal : byte {
    None,
    NotAble,
    EyeTooFar,
    SlotMismatch,
    HeldMismatch,
    OutOfReach,
    NoTarget,
    DigTooFast,
    CellChanged,
    LevelTooLow,
    StaleSlots,
    BadInventory,
    NoPanel,
    NotCreative,
    BadEdit,
    RateLimited,
    GameRule,
    NoAim,
    AlreadyAiming,
    Taken,
    AlreadyMounted,
    NotMounted
}
