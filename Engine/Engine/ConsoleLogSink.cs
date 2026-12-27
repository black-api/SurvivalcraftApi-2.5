#if DEBUG
using System.Diagnostics;
#endif
#if !ANDROID
using System.Text;
#endif

namespace Engine {
    public class ConsoleLogSink : ILogSink {
        public ConsoleLogSink() {
#if !MOBILE
            Console.OutputEncoding = Encoding.UTF8;
#endif
        }

        public LogType MinimumLogType { get; set; }

        public void Log(LogType logType, string message) {
            if (logType >= MinimumLogType) {
                string value;
                string color;
                TextWriter textWriter;
                switch (logType) {
                    case LogType.Debug:
                        value = "DEBUG: ";
                        color = "\u001b[90m";
                        textWriter = Console.Out;
                        break;
                    case LogType.Verbose:
                        value = "INFO: ";
                        color = "";
                        textWriter = Console.Out;
                        break;
                    case LogType.Information:
                        value = "INFO: ";
                        color = "";
                        textWriter = Console.Out;
                        break;
                    case LogType.Warning:
                        value = "WARNING: ";
                        color = "\u001b[93m";
                        textWriter = Console.Out;
                        break;
                    case LogType.Error:
                        value = "ERROR: ";
                        color = "\u001b[91m";
                        textWriter = Console.Error;
                        break;
                    default:
                        value = string.Empty;
                        color = "";
                        textWriter = Console.Out;
                        break;
                }
                textWriter.Write(color);
                textWriter.Write(DateTime.Now.ToString("HH:mm:ss.fff"));
                textWriter.Write(" ");
                textWriter.Write(value);
                textWriter.WriteLine(message);
                textWriter.Write("\u001b[0m");
            }
        }

        public void Dispose() { }
    }
}