namespace Game {
    [Obsolete("Use DeviceVibrationManager instead")]
    public class HardwareManager {
        [Obsolete("Use DeviceVibrationManager.Vibrate instead")]
        public void Vibrate(long ms) {
#if ANDROID
            Engine.Window.Activity.Vibrate(ms);
#endif
        }
    }
}
