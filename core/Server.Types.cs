// Velora - Server.Types.cs (5.0: split out of Server.cs by responsibility - the code is unchanged)
// What the server and the agent hand each other: the host interface, a phone's open result, a native question.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    /// <summary>What the server needs from the agent (the agent posts each call to its window thread).</summary>
    internal interface IVeloraHost
    {
        /// <summary>The whole status as JSON (folders with their ids, states, alerts, lockouts, phone...).</summary>
        string StatusJson();
        /// <summary>Starts a native question for this prompt and later calls prompt.Finish. Returns null, or why it cannot ask now.</summary>
        string Ask(VeloraPrompt prompt);
        /// <summary>Locks one folder (by its id). Returns null or an error.</summary>
        string Lock(string folderId);
        /// <summary>Locks every folder. Returns null or an error.</summary>
        string LockAll();
        /// <summary>
        /// Velora 4.4: opens a folder with a password typed ON A PAIRED PHONE (the server has already checked the phone, its
        /// switch, that the folder is shared, and the try limits). The agent checks the password with the helper exactly as for
        /// a password typed on the PC. Never shows a window on the PC; never returns or keeps the password.
        /// </summary>
        PhoneOpenResult PhoneOpen(string folderId, string password, string phoneName);
        /// <summary>Writes a line into every protected folder's sealed activity log and tells the PC (a setting about phones changed).</summary>
        void Note(string title, string detail);
    }

    /// <summary>The answer to a password typed on a phone. State: allowed | wrong | lockedout | busy | error.</summary>
    internal sealed class PhoneOpenResult
    {
        public string State = "error", Message = "";
        public int AttemptsLeft;
        public long LockedUntilMs;               // ms since 1970 (lockedout)
        public int Alerts; public long AlertLastMs;   // wrong attempts made while it was locked (allowed)
        public static PhoneOpenResult Of(string state, string message) { return new PhoneOpenResult { State = state, Message = message ?? "" }; }
    }

    /// <summary>One question asked in a native window on behalf of a page.</summary>
    internal sealed class VeloraPrompt
    {
        public string Id, Kind, FolderId, Owner, Secret, Ticket;
        public string Device;                     // the phone that asked (null = this PC)
        /// <summary>6.3 (Beam): the words of the question (for a question the server makes itself, such as "allow these files?").</summary>
        public string Info;
        /// <summary>Optional JSON the answer carries back to the page (e.g. a folder's activity, read after its password).</summary>
        public string Data;
        public DateTime Created = DateTime.UtcNow;
        private readonly ManualResetEvent done = new ManualResetEvent(false);
        private string state = "waiting", message = "";
        public string State { get { lock (this) return state; } }
        public string Message { get { lock (this) return message; } }

        /// <summary>The answer: allowed, refused, cancelled or error. Only the first call counts.</summary>
        public void Finish(string newState, string msg) { Finish(newState, msg, null); }

        /// <summary>6.8 (Beam queue): when and in which order the answer was given (a counter, so two answers in the same instant keep their order).</summary>
        public DateTime Answered = DateTime.MinValue;
        public long AnswerSeq;
        private static long answerCounter;
        /// <summary>6.8: called (once, outside the lock) right after the answer is given; Beam uses it to take its place in the queue at the moment of the owner's Yes.</summary>
        public Action OnAnswered;

        public void Finish(string newState, string msg, string data)
        {
            lock (this)
            {
                if (state != "waiting") return;
                state = newState; message = msg ?? ""; Data = data;
                Answered = DateTime.UtcNow; AnswerSeq = Interlocked.Increment(ref answerCounter);
            }
            done.Set();
            Action cb = OnAnswered;
            if (cb != null) { try { cb(); } catch (Exception dx) { Diag.Note("Prompt", dx); } }
        }
        public bool Wait(int ms) { return done.WaitOne(ms); }
    }
}
