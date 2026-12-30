using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LumaPane.Tests
{
    internal static class DeepSeekToneTests
    {
        private static void Require(bool ok)
        {
            if (!ok) throw new InvalidOperationException("DeepSeek theme acknowledgement or revocation failed.");
        }

        private static string Poll(string address, string echo)
        {
            using (var client = new NamedPipeClientStream(".", address, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                client.Connect(2500);
                var bytes = Encoding.ASCII.GetBytes(echo);
                // Exercise partial messages without an actual app or profile.
                client.Write(bytes, 0, 2);
                client.Write(bytes, 2, 5);
                int count = 0;
                while (count < 7)
                {
                    var read = client.ReadAsync(bytes, count, 7 - count);
                    if (!read.Wait(3500) || read.Result == 0) throw new EndOfStreamException();
                    count += read.Result;
                }
                return Encoding.ASCII.GetString(bytes);
            }
        }

        internal static void Run()
        {
            string fixture = Guid.NewGuid().ToString("N");
            string address = DeepSeekTone.Address(fixture);
            using (var tone = new DeepSeekTone(fixture))
            {
                tone.Set("invalid");
                Require(!tone.Applied && !tone.Connected);
                tone.Set("#142536");
                Require(Poll(address, DeepSeekTone.Empty) == "#142536" && !tone.Applied);
                Require(Poll(address, "#ff0000") == "#142536" && !tone.Applied);
                var first = Task.Run(() => Poll(address, "#142536"));
                Require(SpinWait.SpinUntil(() => tone.Applied, 2500) && tone.Connected);
                tone.Set("#abcdef");
                Require(first.Result == "#abcdef" && !tone.Applied && tone.Connected);
                var second = Task.Run(() => Poll(address, "#abcdef"));
                Require(SpinWait.SpinUntil(() => tone.Applied, 2500));
                tone.Set(null);
                Require(second.Result == DeepSeekTone.Empty && !tone.Applied && !tone.Connected);
                tone.Set("#000000");
                Require(Poll(address, DeepSeekTone.Empty) == "#000000");
                tone.Dispose();
                Require(!tone.Applied);
            }
        }
    }
}
