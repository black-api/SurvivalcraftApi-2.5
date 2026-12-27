using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using Engine;

namespace Game;

internal static class LanServices {
    private static class DnsApi {
        public delegate void Callback(int status, nint context, nint data);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern void DnsRecordListFree(nint recordList, int freeType);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceBrowse(nint request, nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceBrowseCancel(nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern nint DnsServiceConstructInstance(string serviceName, string hostName, nint ip4, nint ip6, ushort port, ushort priority, ushort weight, uint propertiesCount, nint keys, nint values);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceDeRegister(nint request, nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern void DnsServiceFreeInstance(nint instance);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceRegister(nint request, nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceResolve(nint request, nint cancel);

        [DllImport("dnsapi.dll", CharSet = CharSet.Unicode)]
        public static extern int DnsServiceResolveCancel(nint cancel);
    }

    internal sealed class DnsPtrRecord {
        public string Name;

        public string Target;

        internal bool Present;
    }

    internal abstract class DnsSdCall {
        private const int RequestPending = 9506;

        private static readonly object s_lock = new object();

        private static readonly Dictionary<int, DnsSdCall> s_calls = new Dictionary<int, DnsSdCall>();

        private static int s_nextKey;

        private readonly List<nint> m_allocations = new List<nint>();

        protected int m_pendingNative;

        private bool m_isFinished;

        public int Key { get; set; }

        public bool IsFinished => m_isFinished;

        protected DnsSdCall() {
            int num;
            while (true) {
                num = Interlocked.Increment(ref s_nextKey);
                if (num <= 0) {
                    Interlocked.Exchange(ref s_nextKey, 0);
                    continue;
                }
                lock (s_lock) {
                    if (!s_calls.ContainsKey(num)) {
                        s_calls.Add(num, this);
                        break;
                    }
                }
            }
            Key = num;
        }

        internal static DnsSdCall Find(nint context) {
            lock (s_lock) {
                s_calls.TryGetValue((int)((IntPtr)context).ToInt64(), out var value);
                return value;
            }
        }

        protected static bool IsPending(int result) {
            return result == 9506;
        }

        protected nint Allocate(int size) {
            nint num = Marshal.AllocHGlobal(size);
            m_allocations.Add(num);
            for (int i = 0; i < size; i++)
            {
                Marshal.WriteByte(num, i, 0);
            }
            return num;
        }

        protected nint AllocateQueryRequest(string queryName, nint callback) {
            nint num = Allocate(32);
            Marshal.WriteInt32(num, 0, 1);
            Marshal.WriteIntPtr(num, 8, AllocateString(queryName));
            Marshal.WriteIntPtr(num, 16, callback);
            Marshal.WriteIntPtr(num, 24, Key);
            return num;
        }

        protected nint AllocateString(string value) {
            nint num = Marshal.StringToHGlobalUni(value);
            m_allocations.Add(num);
            return num;
        }

        protected void BeginNative() {
            m_pendingNative++;
        }

        protected void EndNative() {
            m_pendingNative--;
            if (m_isFinished && m_pendingNative == 0) {
                FreeNative();
            }
        }

        internal void Finish() {
            if (!m_isFinished) {
                m_isFinished = true;
                lock (s_lock) {
                    s_calls.Remove(Key);
                }
                if (m_pendingNative == 0) {
                    FreeNative();
                }
            }
        }

        protected void FreeIfDone() {
            if (m_isFinished && m_pendingNative == 0) {
                FreeNative();
            }
        }

        protected virtual void FreeNative() {
            foreach (nint allocation in m_allocations) {
                if (allocation != IntPtr.Zero) {
                    Marshal.FreeHGlobal(allocation);
                }
            }
            m_allocations.Clear();
        }

        protected void LogCallbackError() {
            Log.Warning("Bonjour callback failed: {0} (Net/Session)", ToString());
        }

        protected void Post(int error, Action<int> callback) {
            int key = Key;
            Action action = () => {
                DnsSdCall value;
                lock (s_lock) {
                    s_calls.TryGetValue(key, out value);
                }
                if (value != null) {
                    callback(error);
                }
            };
            try {
                Dispatcher.Dispatch(action);
            }
            catch (InvalidOperationException) {
                throw;
            }
        }

        internal static void ReportCallbackFault(Exception exception) {
            try {
                Log.Warning("Bonjour callback failed: {0} (Net/Session)", exception.Message);
            }
            catch {
            }
        }
    }

    internal sealed class DnsSdAdvertiser : ILanServiceAdvertiser, IDisposable {
        private readonly string m_instanceName;

        private readonly string m_hostName;

        private DnsSdRegisterCall m_registerCall;

        private double m_retryTime;

        private readonly int m_port;

        private bool m_disposed;

        private bool m_loggedFailure;

        public bool IsDenied => false;

        public DnsSdAdvertiser(int port, string name) {
            m_port = port;
            m_instanceName = name + "." + DnsSdServiceName;
            m_hostName = Dns.GetHostName() + ".local";
            Register();
        }

        public void Register() {
            if (m_disposed || m_registerCall != null) {
                return;
            }
            DnsSdRegisterCall dnsSdRegisterCall = (m_registerCall = new DnsSdRegisterCall(this, m_instanceName, m_hostName, (ushort)m_port));
            int num = dnsSdRegisterCall.Start();
            if (!IsPending(num)) {
                if (m_registerCall == dnsSdRegisterCall) {
                    m_registerCall = null;
                }
                m_retryTime = Now() + 10.0;
                LogFailure("Bonjour advert not registered", num);
            }
        }

        public void Update() {
            if (!m_disposed && m_registerCall == null && Now() >= m_retryTime) {
                Register();
            }
        }

        public void RetryNow() {
            if (!m_disposed && m_registerCall == null) {
                Register();
            }
        }

        public void OnRegistered(DnsSdRegisterCall call, int error) {
            if (!m_disposed && call == m_registerCall) {
                if (error != 0) {
                    m_registerCall = null;
                    m_retryTime = Now() + 10.0;
                    LogFailure("Bonjour advert lost", error);
                }
                else {
                    Log.Information($"Bonjour advert {m_instanceName} registered on port {m_port} (Net/Session)");
                }
            }
        }

        public void Dispose() {
            if (m_disposed) {
                return;
            }
            m_disposed = true;
            try {
                DnsSdRegisterCall registerCall = m_registerCall;
                m_registerCall = null;
                registerCall?.Withdraw();
            }
            catch (Exception ex) {
                Log.Warning("Bonjour advert not withdrawn: {0} (Net/Session)", ex.Message);
            }
        }

        private void LogFailure(string context, int error) {
            if (!m_loggedFailure) {
                m_loggedFailure = true;
                Log.Warning("{0}: error {1} (Net/Session)", context, error);
            }
        }

        private static double Now() {
            return (double)Environment.TickCount64 / 1000.0;
        }

        private static bool IsPending(int result) {
            return result == 9506;
        }
    }

    internal sealed class DnsSdBrowser : ILanServiceBrowser, IDisposable {
        private sealed class Entry {
            public string Name;

            public List<IPEndPoint> Endpoints;

            public double LastSeen;

            public double NextResolve;

            public int Generation;

            public DnsSdResolveCall ResolveCall;
        }

        private sealed class Instance {
        }

        private readonly List<Entry> m_entries = new List<Entry>();

        private List<LanServiceAdvert> m_adverts = new List<LanServiceAdvert>();

        private DnsSdResolveCall m_resolveCall;

        private DnsSdBrowseCall m_browseCall;

        private double m_retryTime;

        private int m_generation;

        private bool m_disposed;

        private bool m_loggedBrowseFailure;

        private bool m_loggedResolveFailure;

        private bool m_loggedRecords;

        public IReadOnlyList<LanServiceAdvert> Adverts => m_adverts;

        public bool IsDenied => false;

        public DnsSdBrowser() {
            StartBrowse();
        }

        private void StartBrowse() {
            if (m_disposed) {
                return;
            }
            DnsSdBrowseCall dnsSdBrowseCall = (m_browseCall = new DnsSdBrowseCall(this));
            int num = dnsSdBrowseCall.Start();
            if (num != 9506) {
                if (m_browseCall == dnsSdBrowseCall) {
                    m_browseCall = null;
                }
                m_retryTime = Now() + 10.0;
                LogFailure("Bonjour browse not started", num);
            }
        }

        internal void OnRecords(DnsSdBrowseCall call, List<DnsPtrRecord> records) {
            if (m_disposed || call != m_browseCall) {
                return;
            }
            if (!m_loggedRecords) {
                m_loggedRecords = true;
                Log.Information("Bonjour browse reported its first advert (Net/Session)");
            }
            double num = Now();
            foreach (DnsPtrRecord record in records ?? new List<DnsPtrRecord>()) {
                if (record == null) {
                    continue;
                }
                Entry entry = m_entries.Find((Entry e) => string.Equals(e.Name, record.Name, StringComparison.OrdinalIgnoreCase));
                if (!record.Present) {
                    if (entry != null) {
                        DnsSdResolveCall resolveCall = entry.ResolveCall;
                        entry.ResolveCall = null;
                        resolveCall?.Cancel();
                        m_entries.Remove(entry);
                        if (entry.Endpoints != null) {
                            UpdateAdverts();
                        }
                    }
                    continue;
                }
                if (entry == null) {
                    if (m_entries.Count >= 64) {
                        continue;
                    }
                    entry = new Entry {
                        Name = record.Name
                    };
                    m_entries.Add(entry);
                }
                entry.Generation = m_generation;
                if (entry.Endpoints == null && entry.ResolveCall == null && num >= entry.NextResolve) {
                    StartResolve(entry, num);
                }
            }
        }

        internal void OnBrowseEnded(DnsSdBrowseCall call, int error) {
            if (!m_disposed && call == m_browseCall) {
                m_browseCall = null;
                m_retryTime = Now() + 10.0;
                LogFailure("Bonjour browse ended", error);
            }
        }

        private void StartResolve(Entry entry, double now) {
            if (!m_disposed && entry != null) {
                DnsSdResolveCall dnsSdResolveCall = (entry.ResolveCall = new DnsSdResolveCall(this, entry.Name));
                entry.LastSeen = now;
                int num = dnsSdResolveCall.Start();
                if (num != 9506 && entry.ResolveCall == dnsSdResolveCall) {
                    entry.ResolveCall = null;
                    entry.NextResolve = now + 10.0;
                    LogResolveFailure(entry.Name, "error " + num);
                }
            }
        }

        internal void OnResolved(DnsSdResolveCall call, int error, List<IPEndPoint> endpoints) {
            if (m_disposed) {
                return;
            }
            Entry entry = m_entries.Find((Entry e) => e.ResolveCall == call);
            if (entry != null) {
                entry.ResolveCall = null;
                if (error == 0 && endpoints != null && endpoints.Count > 0) {
                    entry.Endpoints = endpoints;
                    Log.Information(string.Format("Bonjour advert {0} resolved to {1} (Net/Session)", entry.Name, string.Join(", ", endpoints)));
                    UpdateAdverts();
                }
                else {
                    entry.NextResolve = Now() + 10.0;
                    LogResolveFailure(entry.Name, (error != 0) ? ("error " + error) : "no address");
                }
            }
        }

        private void UpdateAdverts() {
            List<LanServiceAdvert> list = new List<LanServiceAdvert>();
            foreach (Entry entry in m_entries) {
                if (entry.Endpoints != null) {
                    list.Add(new LanServiceAdvert(entry.Name, entry.Endpoints));
                }
            }
            m_adverts = list;
        }

        internal void Restart() {
            if (m_disposed || m_browseCall == null) {
                return;
            }
            Entry[] array = m_entries.FindAll((Entry e) => e.Generation != m_generation).ToArray();
            if (array.Length != 0) {
                m_entries.RemoveAll((Entry e) => e.Generation != m_generation);
                int num = 0;
                do {
                    Entry obj = array[num];
                    DnsSdResolveCall resolveCall = obj.ResolveCall;
                    obj.ResolveCall = null;
                    resolveCall?.Cancel();
                    num++;
                }
                while (num < array.Length);
                UpdateAdverts();
            }
            m_generation++;
            DnsSdBrowseCall browseCall = m_browseCall;
            m_browseCall = null;
            browseCall?.Cancel();
            StartBrowse();
        }

        public void Update() {
            if (m_disposed) {
                return;
            }
            double num = Now();
            if (m_browseCall == null && num >= m_retryTime) {
                StartBrowse();
            }
            Entry[] array = m_entries.ToArray();
            foreach (Entry entry in array) {
                if (entry.ResolveCall != null && num - entry.LastSeen >= 5.0) {
                    DnsSdResolveCall resolveCall = entry.ResolveCall;
                    entry.ResolveCall = null;
                    entry.NextResolve = num + 10.0;
                    resolveCall?.Cancel();
                    LogResolveFailure(entry.Name, "timed out");
                }
            }
        }

        public void RetryNow() {
            if (!m_disposed && m_browseCall == null) {
                StartBrowse();
            }
        }

        private void CancelResolve() {
            DnsSdResolveCall resolveCall = m_resolveCall;
            m_resolveCall = null;
            resolveCall?.Cancel();
        }

        public void Dispose() {
            if (m_disposed) {
                return;
            }
            m_disposed = true;
            try {
                DnsSdBrowseCall browseCall = m_browseCall;
                m_browseCall = null;
                browseCall?.Cancel();
            }
            catch (Exception ex) {
                Log.Warning($"Bonjour browse not cancelled: {ex.Message} (Net/Session)");
            }
            Entry[] array = m_entries.ToArray();
            for (int i = 0; i < array.Length; i++)
            {
                if (array[i].ResolveCall != null) {
                    DnsSdResolveCall resolveCall = array[i].ResolveCall;
                    array[i].ResolveCall = null;
                    resolveCall.Cancel();
                }
            }
            m_entries.Clear();
            m_adverts = new List<LanServiceAdvert>();
            if (!m_loggedRecords) {
                Log.Information("Bonjour browse reported no advert while open; Windows may block multicast DNS on this network (Net/Session)");
            }
        }

        private void LogFailure(string context, int error) {
            if (!m_loggedBrowseFailure) {
                m_loggedBrowseFailure = true;
                Log.Warning("{0}: error {1} (Net/Session)", context, error);
            }
        }

        private void LogResolveFailure(string name, string reason) {
            if (!m_loggedResolveFailure) {
                m_loggedResolveFailure = true;
                Log.Warning("Bonjour advert {0} not resolved: {1} (Net/Session)", name, reason);
            }
        }

        private static double Now() {
            return (double)Environment.TickCount64 / 1000.0;
        }
    }

    internal sealed class DnsSdBrowseCall : DnsSdCall {
        private static readonly DnsApi.Callback s_callback = OnBrowseCallback;

        private readonly DnsSdBrowser m_browser;

        private nint m_request;

        private nint m_cancel;

        public DnsSdBrowseCall(DnsSdBrowser browser) {
            m_browser = browser;
            m_request = AllocateQueryRequest(DnsSdServiceName, Marshal.GetFunctionPointerForDelegate(s_callback));
            m_cancel = Allocate(8);
        }

        public int Start() {
            BeginNative();
            try {
                int num = DnsApi.DnsServiceBrowse(m_request, m_cancel);
                if (num != 9506) {
                    Finish();
                }
                return num;
            }
            catch {
                Finish();
                throw;
            }
            finally {
                EndNative();
            }
        }

        public void Cancel() {
            if (IsFinished) {
                return;
            }
            BeginNative();
            try {
                DnsApi.DnsServiceBrowseCancel(m_cancel);
            }
            finally {
                EndNative();
            }
        }

        private static void OnBrowseCallback(int status, nint context, nint data) {
            DnsSdBrowseCall call = DnsSdCall.Find(context) as DnsSdBrowseCall;
            OnBrowse(status, call, data);
        }

        public void OnCallback(int status, nint records) {
            List<DnsPtrRecord> parsed = default;
            if (records != 0) {
                try {
                    if (status == 0) {
                        parsed = ReadPtrRecords(records);
                    }
                }
                finally {
                    DnsApi.DnsRecordListFree(records, 1);
                }
            }
            if (status == 0 && (parsed == null || parsed.Count == 0)) {
                return;
            }
            Post(status, (int code) => {
                if (code != 0) {
                    Finish();
                    m_browser.OnBrowseEnded(this, code);
                }
                else {
                    m_browser.OnRecords(this, parsed);
                }
            });
        }

        internal static void OnBrowse(int status, DnsSdBrowseCall call, nint records) {
            try {
                if (call == null) {
                    if (records != 0) {
                        DnsApi.DnsRecordListFree(records, 1);
                    }
                }
                else {
                    call.OnCallback(status, records);
                }
            }
            catch (Exception ex) {
                DnsSdCall.ReportCallbackFault(ex);
            }
        }

        public static List<DnsPtrRecord> ReadPtrRecords(nint recordList) {
            List<DnsPtrRecord> list = new List<DnsPtrRecord>();
            for (nint num = recordList; num != IntPtr.Zero; num = Marshal.ReadIntPtr(num))
            {
                if ((ushort)Marshal.ReadInt16(num, 16) == 12) {
                    nint num2 = Marshal.ReadIntPtr(num, 8);
                    if (num2 != IntPtr.Zero) {
                        string text = Marshal.PtrToStringUni(num2);
                        if (string.Equals(text, DnsSdServiceName, StringComparison.OrdinalIgnoreCase)) {
                            nint num3 = Marshal.ReadIntPtr(num, 32);
                            if (num3 != IntPtr.Zero) {
                                string name = Marshal.PtrToStringUni(num3);
                                list.Add(new DnsPtrRecord {
                                    Name = name,
                                    Target = text,
                                    Present = (Marshal.ReadInt32(num, 24) != 0)
                                });
                            }
                        }
                    }
                }
            }
            return list;
        }
    }

    internal sealed class DnsSdRegisterCall : DnsSdCall {
        private static readonly DnsApi.Callback s_callback = OnRegisterCallback;

        private readonly DnsSdAdvertiser m_advertiser;

        private nint m_request;

        private nint m_instance;

        private int m_state;

        public DnsSdRegisterCall(DnsSdAdvertiser advertiser, string instanceName, string hostName, ushort port) {
            m_advertiser = advertiser;
            m_request = Allocate(48);
            Marshal.WriteInt32(m_request, 0, 1);
            Marshal.WriteInt32(m_request, 4, 0);
            Marshal.WriteIntPtr(m_request, 16, Marshal.GetFunctionPointerForDelegate(s_callback));
            Marshal.WriteIntPtr(m_request, 24, Key);
            try {
                m_instance = DnsApi.DnsServiceConstructInstance(instanceName, hostName, IntPtr.Zero, IntPtr.Zero, port, 0, 0, 0u, IntPtr.Zero, IntPtr.Zero);
            }
            catch {
                Finish();
                throw;
            }
            Marshal.WriteIntPtr(m_request, 8, m_instance);
        }

        public int Start() {
            if (m_instance == IntPtr.Zero) {
                m_state = 4;
                Finish();
                return -1;
            }
            BeginNative();
            try {
                int num = DnsApi.DnsServiceRegister(m_request, IntPtr.Zero);
                if (num != 9506) {
                    m_state = 4;
                    Finish();
                }
                return num;
            }
            catch {
                SetFinished();
                throw;
            }
            finally {
                EndNative();
            }
        }

        public void Withdraw() {
            if (m_state == 0) {
                m_state = 2;
            }
            else if (m_state == 1) {
                m_state = 3;
                Deregister();
            }
        }

        public void Deregister() {
            BeginNative();
            try {
                if (DnsApi.DnsServiceDeRegister(m_request, IntPtr.Zero) != 9506) {
                    m_state = 4;
                    Finish();
                }
            }
            catch (Exception ex) {
                SetFinished();
                Log.Warning($"Bonjour advert not withdrawn: {ex.Message} (Net/Session)");
            }
            finally {
                EndNative();
            }
        }

        private static void OnRegisterCallback(int status, nint context, nint instance) {
            DnsSdCall dnsSdCall = DnsSdCall.Find(context);
            OnRegister(status, dnsSdCall as DnsSdRegisterCall, instance);
        }

        internal static void OnRegister(int status, DnsSdRegisterCall call, nint instance) {
            try {
                if (instance != IntPtr.Zero) {
                    DnsApi.DnsServiceFreeInstance(instance);
                }
                call?.Post(status, call.OnCallback);
            }
            catch (Exception ex) {
                DnsSdCall.ReportCallbackFault(ex);
            }
        }

        internal void OnCallback(int status) {
            switch (m_state) {
            case 0:
                if (status == 0) {
                    m_state = 1;
                }
                else {
                    m_state = 4;
                    Finish();
                }
                m_advertiser?.OnRegistered(this, status);
                return;
            case 1:
                m_state = 4;
                Finish();
                m_advertiser?.OnRegistered(this, (status != 0) ? status : (-1));
                return;
            case 2:
                if (status == 0) {
                    m_state = 3;
                    Deregister();
                    return;
                }
                break;
            }
            m_state = 4;
            Finish();
        }

        public void SetFinished() {
            m_state = 4;
            Finish();
        }

        protected override void FreeNative() {
            if (m_instance != IntPtr.Zero) {
                DnsApi.DnsServiceFreeInstance(m_instance);
                m_instance = IntPtr.Zero;
            }
            base.FreeNative();
        }
    }

    internal sealed class DnsSdResolveCall : DnsSdCall {
        private static readonly DnsApi.Callback s_callback = OnResolveCallback;

        private readonly DnsSdBrowser m_browser;

        private nint m_request;

        private nint m_cancel;

        private string m_queryName;

        public DnsSdResolveCall(DnsSdBrowser browser, string queryName) {
            m_browser = browser;
            m_queryName = queryName;
            m_request = AllocateQueryRequest(queryName, Marshal.GetFunctionPointerForDelegate(s_callback));
            m_cancel = Allocate(8);
        }

        public int Start() {
            BeginNative();
            try {
                int num = DnsApi.DnsServiceResolve(m_request, m_cancel);
                if (num != 9506) {
                    Finish();
                }
                return num;
            }
            catch {
                Finish();
                throw;
            }
            finally {
                EndNative();
            }
        }

        public void Cancel() {
            if (IsFinished) {
                return;
            }
            BeginNative();
            try {
                DnsApi.DnsServiceResolveCancel(m_cancel);
            }
            finally {
                EndNative();
            }
        }

        private static void OnResolveCallback(int status, nint context, nint instance) {
            DnsSdResolveCall call = DnsSdCall.Find(context) as DnsSdResolveCall;
            OnResolve(status, call, instance);
        }

        public void OnCallback(int status, nint instance) {
            List<IPEndPoint> parsed = default;
            if (instance != 0) {
                try {
                    if (status == 0) {
                        parsed = ReadEndpoints(instance);
                    }
                }
                finally {
                    DnsApi.DnsServiceFreeInstance(instance);
                }
            }
            Post(status, (int code) => {
                Finish();
                m_browser.OnResolved(this, code, parsed);
            });
        }

        internal static void OnResolve(int status, DnsSdResolveCall call, nint instance) {
            try {
                if (call == null) {
                    if (instance != 0) {
                        DnsApi.DnsServiceFreeInstance(instance);
                    }
                }
                else {
                    call.OnCallback(status, instance);
                }
            }
            catch (Exception ex) {
                DnsSdCall.ReportCallbackFault(ex);
            }
        }

        public static List<IPEndPoint> ReadEndpoints(nint instance) {
            List<IPEndPoint> list = new List<IPEndPoint>();
            int port = (ushort)Marshal.ReadInt16(instance, 32);
            nint num = Marshal.ReadIntPtr(instance, 16);
            if (num != IntPtr.Zero) {
                byte[] array = new byte[4];
                Marshal.Copy(num, array, 0, 4);
                list.Add(new IPEndPoint(new IPAddress(array), port));
            }
            nint num2 = Marshal.ReadIntPtr(instance, 24);
            if (num2 != IntPtr.Zero) {
                byte[] array2 = new byte[16];
                Marshal.Copy(num2, array2, 0, 16);
                list.Add(new IPEndPoint(new IPAddress(array2), port));
            }
            return list;
        }
    }

    private static LanAccess m_access = LanAccess.Allowed;

    public static Action RequestAccessSink;

    public static Func<LanAccess> RefreshAccessSink;

    public static bool CanBroadcast { get; set; } = true;

    public static int RequestAnswerCount { get; private set; }

    public static LanAccess Access {
        get {
            return m_access;
        }
        set {
            if (m_access == value) {
                return;
            }
            m_access = value;
            Log.Information("Local network access: {0} (Net/Session)", value);
            Action accessChanged = AccessChanged;
            if (accessChanged == null) {
                return;
            }
            Delegate[] invocationList = accessChanged.GetInvocationList();
            for (int i = 0; i < invocationList.Length; i++)
            {
                try {
                    ((Action)invocationList[i])();
                }
                catch (Exception arg) {
                    Log.Error($"Local network access change not handled: {arg} (Net/Session)");
                }
            }
        }
    }

    public static string DnsSdServiceName => "_survivalcraft._udp.local.";

    public static event Action AccessChanged;

    public static string GetInstanceName(Guid instanceId) {
        return "Survivalcraft-" + instanceId.ToString("N").Substring(0, 8);
    }

    public static void DisposeQuietly(IDisposable service) {
        try {
            service?.Dispose();
        }
        catch (Exception ex) {
            Log.Warning("Could not close LAN service: {0}", ex.Message);
        }
    }

    public static void RefreshAccess() {
        Func<LanAccess> refreshAccessSink = RefreshAccessSink;
        if (refreshAccessSink == null) {
            Access = m_access;
            return;
        }
        try {
            Access = refreshAccessSink();
        }
        catch (Exception ex) {
            Log.Warning($"Cannot read local network access: {ex.Message} (Net/Session)");
        }
    }

    public static void RequestAccess() {
        Log.Information("Requesting local network access (Net/Session)");
        try {
            RequestAccessSink?.Invoke();
        }
        catch (Exception ex) {
            Log.Warning($"Cannot request local network access: {ex.Message} (Net/Session)");
        }
    }

    public static void ReportRequestAnswered(LanAccess access) {
        RequestAnswerCount++;
    }

    public static void ResetAccessForTests() {
        m_access = LanAccess.Allowed;
        RequestAccessSink = null;
        RefreshAccessSink = null;
        RequestAnswerCount = 0;
        AccessChanged = null;
    }

    public static void OpenPermissionSettings() {
#if ANDROID
        try {
            Android.Content.Context context = Android.App.Application.Context;
            using Android.Content.Intent intent = new(Android.Provider.Settings.ActionApplicationDetailsSettings,
                Android.Net.Uri.Parse("package:" + context.PackageName));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            context.StartActivity(intent);
        }
        catch (Exception ex) {
            Log.Warning($"Cannot open application settings: {ex.Message} (Net/Session)");
        }
#elif IOS
        UIKit.UIApplication.SharedApplication.BeginInvokeOnMainThread(() => {
            using Foundation.NSUrl url = new(UIKit.UIApplication.OpenSettingsUrlString);
            UIKit.UIApplication.SharedApplication.OpenUrl(url, new UIKit.UIApplicationOpenUrlOptions(), null);
        });
#endif
    }

    public static ILanServiceBrowser CreateBrowser() {
        // The native DNS-SD structures below have the Windows 64-bit ABI.
        // Other platforms use UDP discovery and manual addresses.
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) {
            return null;
        }
        ILanServiceBrowser browser = default;
        try {
            PlatformCreateBrowser(out browser);
        }
        catch (Exception ex) {
            Log.Warning($"Bonjour browse unavailable: {ex.Message} (Net/Session)");
            DisposeQuietly(browser);
            return null;
        }
        return browser;
    }

    public static ILanServiceAdvertiser CreateAdvertiser(int port, string name) {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) {
            return null;
        }
        ILanServiceAdvertiser advertiser = default;
        try {
            PlatformCreateAdvertiser(port, name, out advertiser);
        }
        catch (Exception ex) {
            Log.Warning($"Bonjour advert unavailable: {ex.Message} (Net/Session)");
            DisposeQuietly(advertiser);
            return null;
        }
        return advertiser;
    }

    private static void PlatformCreateBrowser(out ILanServiceBrowser browser) {
        browser = new DnsSdBrowser();
    }

    private static void PlatformCreateAdvertiser(int port, string name, out ILanServiceAdvertiser advertiser) {
        advertiser = new DnsSdAdvertiser(port, name);
    }
}
