using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NeonCore;
using UnityEngine;

namespace NeonGateway
{
    /// <summary>
    /// Round 10 (phase 27): the App Store on the iPhone, through Plugins/iOS/NGStore.mm. Every call returns at once;
    /// answers come back as UnitySendMessage calls to the "NGStore" object (StoreRunner). Purchases are built in per
    /// build: the iOS post-process compiles the plugin's store code, links Apple's store framework and writes NGStore =
    /// YES into Info.plist only when Logs/enable_iap exists on the Mac. Without it the plugin is a stub that says "not
    /// available" and the app contains no purchase code at all.
    /// </summary>
    public sealed class NativeStore : IStore
    {
        public const string Receiver = "NGStore";

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int NGStoreAvailable();
        [DllImport("__Internal")] static extern int NGStoreCanPay();
        [DllImport("__Internal")] static extern void NGStoreStart(string receiver);
        [DllImport("__Internal")] static extern void NGStoreFetch(string idsJoined);
        [DllImport("__Internal")] static extern void NGStoreBuy(string productId);
        [DllImport("__Internal")] static extern void NGStoreFinish(string transactionId);
        [DllImport("__Internal")] static extern void NGStoreResend();
        public static bool Supported => true;
#else
        static int NGStoreAvailable() => 0;
        static int NGStoreCanPay() => 0;
        static void NGStoreStart(string receiver) { }
        static void NGStoreFetch(string idsJoined) { }
        static void NGStoreBuy(string productId) { }
        static void NGStoreFinish(string transactionId) { }
        static void NGStoreResend() { }
        public static bool Supported => false;
#endif

        bool available, checkedAvailable;
        public bool Available
        {
            get
            {
                if (!checkedAvailable) { checkedAvailable = true; try { available = NGStoreAvailable() != 0; } catch (Exception) { available = false; } }
                return available;
            }
        }

        public bool CanPay { get { try { return Available && NGStoreCanPay() != 0; } catch (Exception) { return false; } } }

        public event Action<List<StoreProduct>, List<string>, string> Products;
        public event Action<StoreTx> Transaction;

        public void Start() { if (Available) NGStoreStart(Receiver); }
        public void Fetch(string[] ids) { if (Available && ids != null) NGStoreFetch(string.Join("\n", ids)); }
        public void Buy(string id) { if (Available) NGStoreBuy(id ?? ""); else Transaction?.Invoke(new StoreTx { ProductId = id, State = StoreTxState.Failed, Error = "unavailable" }); }
        public void Finish(string id) { if (Available && !string.IsNullOrEmpty(id)) NGStoreFinish(id); }
        public void Resend() { if (Available) NGStoreResend(); }

        // MARK: Answers from the plugin

        /// <summary>"ok" or "err\treason" on the first line; then "P\tid\tprice\ttitle" per product, "X\tid" per unknown id.</summary>
        public void ReceiveProducts(string msg)
        {
            var found = new List<StoreProduct>();
            var invalid = new List<string>();
            string error = null;
            var lines = (msg ?? "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var f = lines[i].Split('\t');
                if (i == 0) { if (f[0] != "ok") error = f.Length > 1 ? f[1] : "error"; continue; }
                if (f[0] == "P" && f.Length >= 4) found.Add(new StoreProduct { Id = f[1], Price = f[2], Title = f[3] });
                else if (f[0] == "X" && f.Length >= 2) invalid.Add(f[1]);
            }
            Products?.Invoke(found, invalid, error);
        }

        /// <summary>"state\ttransactionId\tproductId\terror", state 0 purchasing, 1 purchased, 2 failed, 3 cancelled,
        /// 4 deferred, 5 restored.</summary>
        public void ReceiveTransaction(string msg)
        {
            var f = (msg ?? "").Split('\t');
            if (f.Length < 3 || !int.TryParse(f[0], out int s) || s < 0 || s > 5) return;
            Transaction?.Invoke(new StoreTx { State = (StoreTxState)s, Id = f[1], ProductId = f[2], Error = f.Length > 3 ? f[3] : null });
        }
    }

    /// <summary>
    /// Drives the store on the device and in the Editor: made before the first scene, kept across scenes, named
    /// "NGStore" so the plugin's messages find it. Points the service at the live save, starts the queue listener once
    /// the game has booted, hands early purchases to the save, and installs CashTopUp's sheet. In the Editor and batch
    /// mode the store is the mock (purchases off), so CashTopUp shows only the ways to earn the cash.
    /// </summary>
    public sealed class StoreRunner : MonoBehaviour
    {
        static NativeStore native;
        float nextTick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            Install();
            if (!NativeStore.Supported || Application.isBatchMode) return;
            var go = new GameObject(NativeStore.Receiver);
            DontDestroyOnLoad(go);
            go.AddComponent<StoreRunner>();
            native = new NativeStore();
            StoreService.Use(native);
        }

        /// <summary>Wires the service to the game and CashTopUp to the sheet (Editor and device alike).</summary>
        public static void Install()
        {
            StoreService.Progress = () => Bootstrap.Instance != null && Bootstrap.Instance.State == Bootstrap.Mode.Playing ? Bootstrap.Instance.Session?.Progress : null;
            StoreService.Now = () => Bootstrap.Instance?.Session?.Progress?.PlaytimeSeconds ?? 0;
            StoreService.SaveNow = SaveAndFlush;
            StoreService.Blocked = Blocked;
            StoreService.Arrived -= Arrived;
            StoreService.Arrived += Arrived;
            CashTopUp.Available = () => StoreService.Ready && !StoreService.IsBlocked;
            CashTopUp.Offer = CashTopUpSheet.Offer;
        }

        static void SaveAndFlush()
        {
            var s = Bootstrap.Instance?.Session;
            if (s == null) throw new InvalidOperationException("no session");
            int fails = SaveBridge.Failures;
            s.Save();
            if (!SaveBridge.Flush(3000) || SaveBridge.Failures != fails) throw new InvalidOperationException("save not written");
        }

        /// <summary>No purchase prompt while driving, on a job or in a race. Allowed on foot, or sitting in a car that is
        /// parked in a garage bay with the garage sheet open (the garages work on the car you drove in; it isn't moving).</summary>
        static bool Blocked()
        {
            var g = Bootstrap.Instance;
            if (g == null || g.State != Bootstrap.Mode.Playing || g.City == null) return true;
            bool inGarageBay = g.GarageUi != null && g.GarageUi.IsOpen;
            if (!g.City.IsOnFoot && !inGarageBay) return true;   // driving
            if (g.Missions != null && g.Missions.Active) return true;
            if (g.FinalsRunning) return true;
            return false;
        }

        static void Arrived(int credits)
        {
            var g = Bootstrap.Instance;
            if (g?.Hud != null) g.Hud.Toast(Loc.F("Cash top-up arrived: +{0}", Ui.Credits(credits)), Ui.Gold);
        }

        void Update()
        {
            var game = Bootstrap.Instance;
            if (game == null || game.Session == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextTick) return;
            nextTick = now + 1f;
            // After boot (so nothing lands on the loading screen): start listening; replays wait for a loaded save.
            if (!StoreService.Started && game.State == Bootstrap.Mode.Playing) StoreService.Start();
            StoreService.Tick();
        }

        // UnitySendMessage targets (NGStore.mm).
        void OnStoreProducts(string msg) => native?.ReceiveProducts(msg);
        void OnStoreTx(string msg) => native?.ReceiveTransaction(msg);
    }
}
