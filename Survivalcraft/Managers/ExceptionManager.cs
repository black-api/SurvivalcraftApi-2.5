using Engine;
using Engine.Input;

namespace Game {
    public static class ExceptionManager {
        public static Exception m_error;
        private static readonly Dictionary<Type, (double Last, int Count)> m_suppressed = new();

        public static void LogSwallowed(string context, object source, Exception e) {
            Type type = source?.GetType() ?? typeof(object);
            double now = Time.RealTime;
            int count;
            lock (m_suppressed) {
                if (m_suppressed.TryGetValue(type, out (double Last, int Count) previous) && now - previous.Last < 10) {
                    m_suppressed[type] = (previous.Last, previous.Count + 1);
                    return;
                }
                count = previous.Count;
                m_suppressed[type] = (now, 0);
            }
            string suffix = count == 0 ? string.Empty : $" ({count} similar errors suppressed)";
            Log.Error($"{context} {type.Name} failed{suffix}: {e}");
        }

        public static Exception Error => m_error;

        public static void ReportExceptionToUser(string additionalMessage, Exception e) {
            string arg = MakeFullErrorMessage(additionalMessage, e);
            Log.Error($"{arg}\n{e.StackTrace}");
        }

        public static void DrawExceptionScreen() { }

        public static void UpdateExceptionScreen() { }

        public static string MakeFullErrorMessage(Exception e) => MakeFullErrorMessage(null, e);

        public static string MakeFullErrorMessage(string additionalMessage, Exception e) {
            string text = string.Empty;
            if (!string.IsNullOrEmpty(additionalMessage)) {
                text = additionalMessage;
            }
            for (Exception ex = e; ex != null; ex = ex.InnerException) {
                text = text + (text.Length > 0 ? Environment.NewLine : string.Empty) + ex;
            }
            return text;
        }

        public static bool CheckContinueKey() {
            if (Keyboard.IsKeyDown(Key.F12)
                || Keyboard.IsKeyDown(Key.Back)) {
                return true;
            }
            return false;
        }
    }
}