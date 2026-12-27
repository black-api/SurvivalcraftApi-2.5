using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Game;

public sealed class BoundedWorkers<T> {
    private readonly ConcurrentQueue<T> m_jobs = new ConcurrentQueue<T>();

    private readonly Action m_runJobs;

    private int m_workers;

    private int m_maxWorkers;

    public int MaxWorkers {
        get {
            return m_maxWorkers;
        }
        set {
            m_maxWorkers = value;
        }
    }

    public int RunningCount => Interlocked.CompareExchange(ref m_workers, 0, 0);

    public BoundedWorkers(int maxWorkers, Action runJobs) {
        if (runJobs == null) {
            throw new ArgumentNullException("runJobs");
        }
        m_maxWorkers = maxWorkers;
        m_runJobs = runJobs;
    }

    public void Enqueue(T job) {
        if (!m_jobs.Contains(job)) {
            m_jobs.Enqueue(job);
        }
        TryStartWorker();
    }

    public bool TryDequeue(out T job) {
        return m_jobs.TryDequeue(out job);
    }

    private void TryStartWorker() {
        for (int num = Interlocked.CompareExchange(ref m_workers, 0, 0); num < m_maxWorkers; num = Interlocked.CompareExchange(ref m_workers, 0, 0))
        {
            if (Interlocked.CompareExchange(ref m_workers, num + 1, num) == num) {
                Task.Run(() => {
                    RunWorker();
                });
                break;
            }
        }
    }

    private void RunWorker() {
        try {
            m_runJobs();
        }
        finally {
            Interlocked.Decrement(ref m_workers);
            if (m_jobs.TryPeek(out var _)) {
                TryStartWorker();
            }
        }
    }
}
