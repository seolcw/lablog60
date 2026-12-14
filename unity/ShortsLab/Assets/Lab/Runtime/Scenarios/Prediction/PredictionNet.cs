using System.Collections.Generic;

namespace ShortsLab.Scenarios
{
    /// <summary>One tick of the player's input, numbered so the server can say which ones it has applied.</summary>
    public struct MoveInput
    {
        public int Seq;
        public int Dir; // -1 left, 0 none, +1 right
    }

    /// <summary>What the server sends back: its position and the last input it applied.</summary>
    public struct ServerState
    {
        public float X;
        public int LastSeq;
    }

    /// <summary>
    /// Client-side prediction and server reconciliation, after Gabriel Gambetta's "Fast-Paced Multiplayer" (Part II).
    /// One client and one authoritative server run in the same tick, joined by two queues that delay every
    /// message by `Lag` ticks each way.
    ///   no prediction     the client only shows what the server last said
    ///   prediction        the client applies its own input at once, then takes the server's word when it arrives
    ///   reconciliation    after taking the server's word, the client replays the inputs the server has not seen yet
    /// Prediction without reconciliation loses the unseen inputs on every server message: while the input holds
    /// steady the loss is hidden (the server advanced as far as the client predicted), but every change of input
    /// snaps the client back for one round trip.
    /// </summary>
    public sealed class PredictionNet
    {
        public const float Speed = 3f; // world units per second

        /// <summary>The movement rule. The client and the server both run exactly this.</summary>
        public static float Step(float x, int dir) => x + dir * Speed * LabConst.Dt;

        public readonly int Lag;        // one-way delay in ticks
        public readonly int SendEvery;  // the server sends a state every this many ticks
        public readonly bool Predict, Reconcile;

        public float ClientX { get; private set; } // what the player sees
        public float ServerX { get; private set; } // the truth
        public int Tick { get; private set; }

        /// <summary>Number of the newest input sent, and of the newest one the server has confirmed to the client.</summary>
        public int SentSeq => nextSeq;
        public int AckedSeq { get; private set; }

        /// <summary>How far the last server message moved the client away from where it stood (0 when it agreed).</summary>
        public float Correction { get; private set; }

        struct Timed<T> { public int Arrive; public T Msg; }
        readonly Queue<Timed<MoveInput>> toServer = new Queue<Timed<MoveInput>>();
        readonly Queue<Timed<ServerState>> toClient = new Queue<Timed<ServerState>>();
        readonly List<MoveInput> pending = new List<MoveInput>(); // sent, not yet acknowledged
        int nextSeq, serverSeq;

        public PredictionNet(float startX, int lag, int sendEvery, bool predict, bool reconcile)
        {
            ClientX = ServerX = startX;
            Lag = lag;
            SendEvery = sendEvery;
            Predict = predict;
            Reconcile = predict && reconcile;
        }

        public void Advance(int dir)
        {
            Tick++;
            Correction = 0f;

            // Client: number the input, send it, and (with prediction) apply it without waiting.
            var input = new MoveInput { Seq = ++nextSeq, Dir = dir };
            toServer.Enqueue(new Timed<MoveInput> { Arrive = Tick + Lag, Msg = input });
            if (Predict) ClientX = Step(ClientX, dir);
            if (Reconcile) pending.Add(input); // kept until the server confirms it

            // Server: apply every input that has arrived, with the same rule.
            while (toServer.Count > 0 && toServer.Peek().Arrive <= Tick)
            {
                MoveInput m = toServer.Dequeue().Msg;
                ServerX = Step(ServerX, m.Dir);
                serverSeq = m.Seq;
            }
            if (Tick % SendEvery == 0)
                toClient.Enqueue(new Timed<ServerState> { Arrive = Tick + Lag, Msg = new ServerState { X = ServerX, LastSeq = serverSeq } });

            // Client: a state from the server. It is `Lag` ticks old and knows nothing of the newest inputs.
            while (toClient.Count > 0 && toClient.Peek().Arrive <= Tick)
            {
                float before = ClientX;
                ServerState s = toClient.Dequeue().Msg;
                AckedSeq = s.LastSeq;
                Receive(s);
                if (Predict) Correction = ClientX - before;
            }
        }

        /// <summary>The server is the authority: take its position, then redo what it has not seen.</summary>
        void Receive(ServerState s)
        {
            ClientX = s.X;
            if (!Reconcile) return;

            DropAcked(s.LastSeq);
            foreach (var p in pending)
                ClientX = Step(ClientX, p.Dir);
        }

        void DropAcked(int seq) => pending.RemoveAll(p => p.Seq <= seq);

        /// <summary>Something only the server knows about moves the player (another player's shove, say).</summary>
        public void ShoveOnServer(float dx) => ServerX += dx;

        // ---- for drawing the messages in flight: progress runs from 0 (just sent) to 1 (arriving)

        public IEnumerable<(float progress, int dir)> InputsInFlight()
        {
            foreach (var t in toServer) yield return (1f - (t.Arrive - Tick) / (float)Lag, t.Msg.Dir);
        }

        public IEnumerable<float> StatesInFlight()
        {
            foreach (var t in toClient) yield return 1f - (t.Arrive - Tick) / (float)Lag;
        }
    }
}
