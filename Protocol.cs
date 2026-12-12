// PPEB Transfer - the XFER wire protocol and the connection thread.
// The PC listens on TCP port 10000 and the PicoPEB connects to it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PPEBTransfer
{
    enum JobKind { List, Send, Get }

    class Job
    {
        public JobKind Kind;
        public string Remote;   // List: folder.  Send/Get: full SD card path.
        public string Local;    // Send: source file.  Get: destination file.
        public int Failures;    // times the connection failed during this job

        public override string ToString()
        {
            if (Kind == JobKind.List) return "List  " + Remote;
            if (Kind == JobKind.Send) return "Send  " + Path.GetFileName(Local) + "  ->  " + Remote;
            return "Get   " + Remote + "  ->  " + Local;
        }
    }

    class RemoteEntry
    {
        public string Name;
        public bool IsFolder;
    }

    // A problem with a file on the PC, found before anything was sent.
    // The connection is still good, so the session carries on.
    class LocalFileException : Exception
    {
        public LocalFileException(string message) : base(message) { }
    }

    static class Wire
    {
        public const int Port = 10000;
        const int MaxListing = 1024 * 1024;

        // Paths travel with a one-byte length. 0 ends the session and
        // 255 means "fetch", so a path can be 1 to 254 bytes of ASCII.
        public static string CheckPath(string path)
        {
            if (path.Length < 1 || path.Length > 254) return "The SD card path is too long.";
            foreach (char c in path)
                if (c < ' ' || c > '~') return "The name has characters the transfer can't carry (plain English letters, digits and symbols only).";
            return null;
        }

        public static void Send(Stream net, Job job, Action<long, long> progress)
        {
            FileStream file;
            try { file = new FileStream(job.Local, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (Exception ex) { throw new LocalFileException(ex.Message); }
            using (file)
            {
                long length = file.Length;
                if (length > int.MaxValue) throw new LocalFileException("The file is too large.");
                string problem = CheckPath(job.Remote);
                if (problem != null) throw new LocalFileException(problem);

                byte[] name = Encoding.ASCII.GetBytes(job.Remote);
                byte[] head = new byte[1 + name.Length + 4];
                head[0] = (byte)name.Length;
                Array.Copy(name, 0, head, 1, name.Length);
                WriteLength(head, 1 + name.Length, (uint)length);
                net.Write(head, 0, head.Length);

                byte[] buffer = new byte[1024];
                long done = 0;
                while (done < length)
                {
                    int n = file.Read(buffer, 0, (int)Math.Min(buffer.Length, length - done));
                    if (n <= 0) throw new IOException("The PC file ended early.");
                    net.Write(buffer, 0, n);
                    done += n;
                    progress(done, length);
                }
            }
        }

        public static long Get(Stream net, Job job, Action<long, long> progress)
        {
            string problem = CheckPath(job.Remote);
            if (problem != null) throw new LocalFileException(problem);

            // Download to a temporary file so a failure never damages an existing one.
            string temp = job.Local + ".part";
            FileStream file;
            try { file = new FileStream(temp, FileMode.Create, FileAccess.Write); }
            catch (Exception ex) { throw new LocalFileException(ex.Message); }
            bool complete = false;
            long length = 0;
            try
            {
                using (file)
                {
                    length = Request(net, job.Remote);
                    byte[] buffer = new byte[1024];
                    long done = 0;
                    while (done < length)
                    {
                        int n = net.Read(buffer, 0, (int)Math.Min(buffer.Length, length - done));
                        if (n <= 0) throw new IOException("The PicoPEB closed the connection.");
                        file.Write(buffer, 0, n);
                        done += n;
                        progress(done, length);
                    }
                }
                if (File.Exists(job.Local)) File.Replace(temp, job.Local, null);
                else File.Move(temp, job.Local);
                complete = true;
            }
            finally
            {
                if (!complete) try { File.Delete(temp); } catch { }
            }
            return length;
        }

        public static List<RemoteEntry> ListFolder(Stream net, string folder, List<string> rawLines)
        {
            string problem = CheckPath(folder);
            if (problem != null) throw new LocalFileException(problem);
            long length = Request(net, folder);
            if (length > MaxListing) throw new IOException("The folder listing was unexpectedly large.");
            byte[] data = ReadExactly(net, (int)length);

            List<RemoteEntry> result = new List<RemoteEntry>();
            StringBuilder line = new StringBuilder();
            foreach (byte b in data)
            {
                if (b >= ' ') { line.Append((char)b); continue; }
                if (line.Length > 0) AddEntry(result, line.ToString(), rawLines);
                line.Length = 0;
            }
            if (line.Length > 0) AddEntry(result, line.ToString(), rawLines);
            return result;
        }

        // The card lists files as "F:name" and folders as "D:name".
        static void AddEntry(List<RemoteEntry> list, string line, List<string> rawLines)
        {
            rawLines.Add(line);
            RemoteEntry e = new RemoteEntry();
            bool prefixed = line.Length > 2 && (line[1] == ':' || line[1] == ' ') && (line[0] == 'F' || line[0] == 'D');
            e.IsFolder = prefixed && line[0] == 'D';
            e.Name = prefixed ? line.Substring(2) : line;
            e.Name = e.Name.TrimEnd('/');
            if (e.Name.Length == 0 || e.Name == "." || e.Name == "..") return;
            list.Add(e);
        }

        static long Request(Stream net, string path)
        {
            byte[] name = Encoding.ASCII.GetBytes(path);
            byte[] head = new byte[2 + name.Length];
            head[0] = 0xFF;
            head[1] = (byte)name.Length;
            Array.Copy(name, 0, head, 2, name.Length);
            net.Write(head, 0, head.Length);
            byte[] l = ReadExactly(net, 4);
            return ((long)l[0] << 24) | ((long)l[1] << 16) | ((long)l[2] << 8) | (long)l[3];
        }

        static void WriteLength(byte[] b, int at, uint v)
        {
            b[at] = (byte)(v >> 24);
            b[at + 1] = (byte)(v >> 16);
            b[at + 2] = (byte)(v >> 8);
            b[at + 3] = (byte)v;
        }

        static byte[] ReadExactly(Stream net, int count)
        {
            byte[] data = new byte[count];
            int done = 0;
            while (done < count)
            {
                int n = net.Read(data, done, count - done);
                if (n <= 0) throw new IOException("The PicoPEB closed the connection.");
                done += n;
            }
            return data;
        }
    }

    // One session: wait for the PicoPEB, then work through the queue until
    // the user disconnects or the connection drops. Events fire on the
    // session thread; the window moves them to its own thread.
    class Session
    {
        readonly List<Job> queue;       // shared with the window; lock before use
        TcpListener listener;
        TcpClient client;
        Thread thread;
        volatile bool stopRequested;
        public volatile bool AutoDisconnect;
        public volatile bool Connected;

        public event Action<string> Log;
        public event Action OnConnected;
        public event Action<Job> JobStarted;
        public event Action<Job, bool> JobEnded;                  // job, succeeded
        public event Action<string, List<RemoteEntry>> Listed;
        public event Action<long, long> Progress;
        public event Action Ended;

        public Session(List<Job> sharedQueue) { queue = sharedQueue; }

        // Throws if port 10000 can't be opened.
        public void Start()
        {
            listener = new TcpListener(IPAddress.Any, Wire.Port);
            listener.ExclusiveAddressUse = true;
            listener.Start();
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Start();
        }

        public void Stop()
        {
            stopRequested = true;
            if (!Connected) try { listener.Stop(); } catch { }
            lock (queue) Monitor.PulseAll(queue);
        }

        public void WaitForExit(int milliseconds)
        {
            if (thread != null) thread.Join(milliseconds);
        }

        void Run()
        {
            try
            {
                client = listener.AcceptTcpClient();
                listener.Stop();
                Connected = true;
                client.ReceiveTimeout = 60000;
                client.SendTimeout = 60000;
                NetworkStream net = client.GetStream();
                Log("PicoPEB connected from " + client.Client.RemoteEndPoint);
                OnConnected();
                Work(net);
                net.WriteByte(0);       // no more commands
                Log("Disconnected.");
            }
            catch (Exception ex)
            {
                if (!Connected && stopRequested) Log("Stopped waiting.");
                else
                {
                    Log("Connection problem: " + ex.Message);
                    Log("Anything unfinished stays in the queue. Connect again and press T on the TI.");
                }
            }
            finally
            {
                Connected = false;
                try { listener.Stop(); } catch { }
                if (client != null) client.Close();
                Ended();
            }
        }

        void Work(NetworkStream net)
        {
            bool didSomething = false;
            while (!stopRequested)
            {
                Job job = null;
                lock (queue)
                {
                    if (queue.Count > 0) job = queue[0];
                    else if (!(AutoDisconnect && didSomething)) Monitor.Wait(queue, 300);
                }
                if (job == null)
                {
                    if (AutoDisconnect && didSomething) return;
                    // Readable with nothing to read means the other end has closed.
                    if (client.Client.Poll(0, SelectMode.SelectRead))
                    {
                        if (client.Available == 0) throw new IOException("The PicoPEB closed the connection while idle.");
                        throw new IOException("The PicoPEB sent unexpected data.");
                    }
                    continue;
                }

                JobStarted(job);
                bool ok = false;
                try
                {
                    if (job.Kind == JobKind.Send)
                    {
                        Wire.Send(net, job, Progress);
                        Log("Sent " + job.Remote);
                    }
                    else if (job.Kind == JobKind.Get)
                    {
                        long n = Wire.Get(net, job, Progress);
                        Log("Received " + job.Remote + " (" + n + " bytes)");
                        if (n == 0) Log("Note: that file arrived empty.");
                    }
                    else
                    {
                        List<string> raw = new List<string>();
                        List<RemoteEntry> entries = Wire.ListFolder(net, job.Remote, raw);
                        Log("Listing of " + job.Remote + ": " + raw.Count + " line(s)");
                        foreach (string line in raw) Log("    [" + line + "]");
                        Listed(job.Remote, entries);
                    }
                    ok = true;
                }
                catch (LocalFileException ex)
                {
                    Log("Skipped: " + job + " - " + ex.Message);
                }
                catch
                {
                    // A failed listing is dropped so it can't block the queue.
                    // So is a transfer that has now failed twice.
                    job.Failures++;
                    if (job.Kind == JobKind.List || job.Failures >= 2)
                    {
                        lock (queue) queue.Remove(job);
                        Log("Removed from the queue: " + job);
                    }
                    JobEnded(job, false);
                    throw;
                }
                lock (queue) queue.Remove(job);
                JobEnded(job, ok);
                if (job.Kind != JobKind.List) didSomething = true;
            }
        }
    }
}
