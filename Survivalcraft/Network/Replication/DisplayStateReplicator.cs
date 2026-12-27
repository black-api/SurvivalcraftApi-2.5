using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class DisplayStateReplicator : IDisposable {
    private sealed class ClientState {
        public Func<Point2, bool> IsResident;

        public Action<Message> Send;

        public readonly HashSet<Point2> Chunks = new HashSet<Point2>();

        public readonly Queue<Point2> Order = new Queue<Point2>();

        public readonly Dictionary<Point2, List<CellFace>> Queued = new Dictionary<Point2, List<CellFace>>();

        public readonly HashSet<CellFace> QueuedFaces = new HashSet<CellFace>();
    }

    private readonly ElectricDisplayLevels m_levels;

    private readonly Dictionary<NetworkClient, ClientState> m_clients = new Dictionary<NetworkClient, ClientState>();

    private readonly List<CellFace> m_dirty = new List<CellFace>();

    private readonly HashSet<CellFace> m_dirtySet = new HashSet<CellFace>();

    private readonly List<Point2> m_chunks = new List<Point2>();

    private readonly List<CellFace> m_faces = new List<CellFace>();

    private bool m_disposed;

    public int ClientsCount => m_clients.Count;

    public long StatesSent { get; private set; }

    public long BytesSent { get; private set; }

    public DisplayStateReplicator(ElectricDisplayLevels levels) {
        m_levels = levels ?? throw new ArgumentNullException("levels");
        m_levels.Changed += OnChanged;
    }

    public int GetQueuedCount(NetworkClient client) {
        if (!m_clients.TryGetValue(client, out var value)) {
            return 0;
        }
        return value.QueuedFaces.Count;
    }

    public void AddClient(NetworkClient client, Func<Point2, bool> isResident, Action<Message> send) {
        m_clients.Add(client, new ClientState {
            IsResident = isResident,
            Send = send
        });
    }

    public void RemoveClient(NetworkClient client) {
        m_clients.Remove(client);
    }

    public void Flush() {
        foreach (ClientState value in m_clients.Values) {
            Flush(value);
        }
        m_dirty.Clear();
        m_dirtySet.Clear();
    }

    private void Flush(ClientState state) {
        m_chunks.Clear();
        foreach (Point2 chunk2 in state.Chunks) {
            if (!state.IsResident(chunk2)) {
                m_chunks.Add(chunk2);
            }
        }
        foreach (Point2 chunk3 in m_chunks) {
            state.Chunks.Remove(chunk3);
            if (!state.Queued.TryGetValue(chunk3, out var value)) {
                continue;
            }
            foreach (CellFace item in value) {
                state.QueuedFaces.Remove(item);
            }
            state.Queued.Remove(chunk3);
        }
        m_chunks.Clear();
        foreach (CellFace item2 in m_dirty) {
            Point2 chunk = ElectricDisplayLevels.GetChunk(item2);
            if (state.Chunks.Contains(chunk)) {
                Enqueue(state, item2);
            }
        }
        foreach (Point2 chunk4 in m_levels.Chunks) {
            if (!state.Chunks.Contains(chunk4) && state.IsResident(chunk4)) {
                m_chunks.Add(chunk4);
            }
        }
        foreach (Point2 chunk5 in m_chunks) {
            state.Chunks.Add(chunk5);
            m_faces.Clear();
            m_levels.GetChunkFaces(chunk5, m_faces);
            foreach (CellFace face in m_faces) {
                Enqueue(state, face);
            }
        }
        m_chunks.Clear();
        m_faces.Clear();
        if (state.QueuedFaces.Count > 0) {
            Send(state);
        }
    }

    private static void Enqueue(ClientState state, CellFace key) {
        if (DisplayStatesMessage.IsSendable(key) && state.QueuedFaces.Add(key)) {
            Point2 chunk = ElectricDisplayLevels.GetChunk(key);
            if (!state.Queued.TryGetValue(chunk, out var value)) {
                value = new List<CellFace>();
                state.Queued.Add(chunk, value);
                state.Order.Enqueue(chunk);
            }
            value.Add(key);
        }
    }

    private void Send(ClientState state) {
        int num = 0;
        DisplayStatesMessage displayStatesMessage = null;
        int num2 = 0;
        int num3 = 0;
        bool flag = false;
        while (state.Order.Count > 0 && !flag) {
            Point2 key = state.Order.Peek();
            if (!state.Queued.TryGetValue(key, out var value)) {
                state.Order.Dequeue();
                continue;
            }
            int i;
            for (i = 0; i < value.Count; i++) {
                if (displayStatesMessage != null && displayStatesMessage.States.Count >= 256) {
                    SendMessage(state, displayStatesMessage);
                    displayStatesMessage = null;
                }
                int num4 = 3;
                if (displayStatesMessage == null) {
                    num4 += 10;
                }
                else if (num2 != key.X || num3 != key.Y) {
                    num4 += 8;
                }
                if (num + num4 > 2048 && num > 0) {
                    flag = true;
                    break;
                }
                if (displayStatesMessage == null) {
                    displayStatesMessage = new DisplayStatesMessage();
                }
                CellFace cellFace = value[i];
                byte level = (byte)(m_levels.TryGetLevel(cellFace, out var level2) ? ((byte)level2) : 0);
                displayStatesMessage.States.Add(new DisplayState {
                    Face = cellFace,
                    Level = level
                });
                state.QueuedFaces.Remove(cellFace);
                num += num4;
                num2 = key.X;
                num3 = key.Y;
            }
            if (i == value.Count) {
                state.Queued.Remove(key);
                state.Order.Dequeue();
            }
            else {
                value.RemoveRange(0, i);
            }
        }
        if (displayStatesMessage != null) {
            SendMessage(state, displayStatesMessage);
        }
    }

    private void SendMessage(ClientState state, DisplayStatesMessage message) {
        StatesSent += message.States.Count;
        BytesSent += DisplayStatesMessage.GetSize(message.States);
        state.Send(message);
    }

    private void OnChanged(CellFace key) {
        if (m_clients.Count > 0 && m_dirtySet.Add(key)) {
            m_dirty.Add(key);
        }
    }

    public void Dispose() {
        if (!m_disposed) {
            m_disposed = true;
            m_levels.Changed -= OnChanged;
            m_clients.Clear();
            m_dirty.Clear();
            m_dirtySet.Clear();
        }
    }
}
