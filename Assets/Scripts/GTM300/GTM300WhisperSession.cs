using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Panacea.GTM300
{
    // One model per caption session. All blocking pipe I/O runs off the Unity thread.
    internal sealed class GTM300WhisperSession : IDisposable
    {
        private const int Ready = 0x47544D02;
        private readonly string executable;
        private readonly object gate = new object();
        private Process child;
        private BinaryReader output;
        private Stream input;
        private bool unavailable;
        private volatile bool disposed;

        internal GTM300WhisperSession(string path)
        {
            executable = path;
            Task.Run(() => { lock (gate) Connect(); });
        }

        private bool Connect()
        {
            if (disposed || unavailable) return false;
            if (child != null) return true;
            try
            {
                child = Process.Start(new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    CreateNoWindow = true, UseShellExecute = false,
                    RedirectStandardInput = true, RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                child.BeginErrorReadLine();
                input = child.StandardInput.BaseStream;
                output = new BinaryReader(child.StandardOutput.BaseStream);
                using (var timer = Watchdog(child))
                    if (output.ReadInt32() != Ready) throw new InvalidDataException();
                UnityEngine.Debug.Log("[GTM300-STT-WORKER] ready");
                return true;
            }
            catch (Exception e)
            {
                Disable(e);
                return false;
            }
        }

        // If a helper crashes or stops responding the caller can still transcribe via the CLI.
        private static Timer Watchdog(Process process) =>
            new Timer(_ => Terminate(process), null, 12000, Timeout.Infinite);

        private static void Terminate(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        internal string Decode(float[] mono, int threads, int context, int beam, string vocabulary, CancellationToken token)
        {
            lock (gate)
            {
                if (!Connect()) return null;
                token.ThrowIfCancellationRequested();
                int bytes = Encoding.UTF8.GetByteCount(vocabulary);
                if (bytes >= 1024) throw new ArgumentOutOfRangeException(nameof(vocabulary));
                var packet = new byte[20+bytes+mono.Length*4];
                Buffer.BlockCopy(new[] { mono.Length, threads, context, beam, bytes }, 0, packet, 0, 20);
                Encoding.UTF8.GetBytes(vocabulary, 0, vocabulary.Length, packet, 20);
                Buffer.BlockCopy(mono, 0, packet, 20+bytes, mono.Length*4);
                try
                {
                    using (var timeout = Watchdog(child))
                    {
                        input.Write(packet, 0, packet.Length);
                        input.Flush();
                        // A late cancellation must never interrupt the next request.
                        var cancelGate = new object();
                        bool reading = true;
                        void Interrupt()
                        {
                            lock (cancelGate)
                            {
                                if (!reading) return;
                                try { input.Write(new byte[4], 0, 4); input.Flush(); }
                                catch (IOException) { }
                            }
                        }
                        try
                        {
                            using (token.Register(() => ThreadPool.QueueUserWorkItem(_ => Interrupt())))
                            {
                                int size = output.ReadInt32();
                                if (size < 0 || size > 65536) throw new InvalidDataException();
                                var text = output.ReadBytes(size);
                                if (text.Length != size) throw new EndOfStreamException();
                                return Encoding.UTF8.GetString(text).Trim();
                            }
                        }
                        finally { lock (cancelGate) reading = false; }
                    }
                }
                catch (Exception e)
                {
                    Disable(e);
                    return null;
                }
            }
        }

        private void Disable(Exception e)
        {
            unavailable = true;
            Close();
            if (!disposed) UnityEngine.Debug.LogWarning("[GTM300-STT-WORKER] CLI fallback " + e.GetType().Name);
        }

        private void Close()
        {
            if (child == null) return;
            Terminate(child);
            child.Dispose();
            child = null;
            input = null;
            output = null;
        }

        public void Dispose()
        {
            disposed = true;
            // Never wait for inference or process startup in OnDisable.
            if (Monitor.TryEnter(gate))
            {
                try { Close(); }
                finally { Monitor.Exit(gate); }
            }
            else Task.Run(() => { lock (gate) Close(); });
        }
    }
}
