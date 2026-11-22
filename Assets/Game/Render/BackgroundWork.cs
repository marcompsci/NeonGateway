using System;
using System.Collections.Generic;
using System.Threading;

namespace NeonGateway
{
    /// <summary>
    /// Round 8: one background worker thread for work that only touches plain data and files - writing perf.txt and
    /// errors.txt, and (on the iPhone) verifying and storing saves - so the frame never waits on a disk write or a
    /// save's verification parse. Jobs run one at a time, in the order queued. Nothing here may touch a Unity object.
    /// `Flush` waits (bounded) for the queue to empty: the app going to the background, quitting, or a test.
    /// A job that throws is caught and handed to CrashGuard (thread-safe), never lost silently.
    /// </summary>
    public static class BackgroundWork
    {
        static readonly Queue<Action> queue = new Queue<Action>();
        static readonly object gate = new object();
        static Thread thread;
        static int busy;
        public static int Completed { get; private set; }
        public static int Failed { get; private set; }

        /// <summary>When false (or the platform can't start threads) jobs run inline, on the caller.</summary>
        public static bool Threaded = true;

        public static void Run(Action job)
        {
            if (job == null) return;
            if (!Threaded || !EnsureThread()) { Execute(job); return; }
            lock (gate)
            {
                queue.Enqueue(job);
                Monitor.PulseAll(gate);   // the worker, not a Flush waiter, must wake
            }
        }

        static bool EnsureThread()
        {
            if (thread != null && thread.IsAlive) return true;
            try
            {
                thread = new Thread(Loop) { IsBackground = true, Name = "NG Background", Priority = ThreadPriority.BelowNormal };
                thread.Start();
                return true;
            }
            catch (Exception) { Threaded = false; return false; }
        }

        static void Loop()
        {
            while (true)
            {
                Action job;
                lock (gate)
                {
                    while (queue.Count == 0) Monitor.Wait(gate);
                    job = queue.Dequeue();
                    busy = 1;
                }
                Execute(job);
                lock (gate)
                {
                    busy = 0;
                    Monitor.PulseAll(gate);
                }
            }
        }

        static void Execute(Action job)
        {
            try { job(); Completed++; }
            catch (Exception e)
            {
                Failed++;
                CrashGuard.Capture("[NG Background] job failed: " + e.Message, e.StackTrace, UnityEngine.LogType.Exception);
            }
        }

        /// <summary>Waits until every queued job has run, at most `timeoutMs`. True when the queue is empty.</summary>
        public static bool Flush(int timeoutMs = 2000)
        {
            if (thread == null) return true;
            var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            lock (gate)
            {
                while (queue.Count > 0 || busy != 0)
                {
                    var left = until - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) return false;
                    Monitor.Wait(gate, left);
                }
            }
            return true;
        }

        public static int Pending { get { lock (gate) return queue.Count + busy; } }
    }
}
