using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using ReactorSim.Browser;

namespace ReactorSim.BrowserHost
{
    [SupportedOSPlatform("browser")]
    public static partial class BrowserExports
    {
        [JSExport]
        public static string GetCapabilities() => PlaytestBridge.GetCapabilities();
        [JSExport]
        public static string Initialize(string requestJson) => PlaytestBridge.Initialize(requestJson);
        [JSExport]
        public static string GetSnapshotJson() => PlaytestBridge.GetSnapshotJson();
        [JSExport]
        public static string DispatchJson(string commandJson) => PlaytestBridge.DispatchJson(commandJson);
        [JSExport]
        public static string BeginDailyDispatchJson(string commandJson) => PlaytestBridge.BeginDailyDispatchJson(commandJson);
        [JSExport]
        public static string ContinueDailyDispatchJson() => PlaytestBridge.ContinueDailyDispatchJson();
#if RUNTIME_PROFILE
        [JSExport]
        public static string DispatchProfileJson(string commandJson) => PlaytestBridge.DispatchProfileJson(commandJson);
#endif
    }
}
