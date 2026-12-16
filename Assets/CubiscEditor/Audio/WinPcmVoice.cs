#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Cubisc.Audio;

namespace Cubisc.Studio.Audio
{
    // Used only for auditioning source media before the Wwise external-source templates exist.
    // Independent waveOut streams avoid PlaySound's process-wide single-voice behaviour.
    internal sealed class WinPcmVoice : IAudioVoice
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat
        {
            public ushort Tag, Channels;
            public uint Rate, ByteRate;
            public ushort Align, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveHeader
        {
            public IntPtr Data;
            public uint Length, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }

        sealed class Buffer
        {
            public IntPtr Data, Header;
            public bool Prepared;
        }

        [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle, uint device, ref WaveFormat fmt, IntPtr callback, IntPtr user, uint flags);
        [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, uint bytes);
        [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, uint bytes);
        [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle, IntPtr header, uint bytes);
        [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
        [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);

        static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();
        static readonly int FlagsOffset = Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Flags)).ToInt32();
        readonly Buffer[] buffers = { new Buffer(), new Buffer(), new Buffer(), new Buffer() };
        readonly FileStream stream;
        readonly Func<float> gain;
        readonly byte[] block;
        readonly bool english;
        IntPtr output;
        readonly int frameBytes;
        readonly long totalFrames, fadeInFrames, fadeOutFrames;
        long remaining, sampleFrame;
        int cursor;
        bool stopped;

        public WinPcmVoice(string path, Func<float> gain, AudioSlice slice = default, bool english = false)
        {
            this.gain = gain;
            this.english = english;
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                var format = ReadFormat(stream, out remaining);
                int rate = (int)format.Rate;
                frameBytes = format.Align;
                long start = AudioSlice.Frames(slice.StartMs, rate);
                long available = remaining / frameBytes - start;
                if (available <= 0) throw new InvalidDataException(english ? "Audio in point exceeds source length" : "音频入点超出源文件范围");
                stream.Position += start * frameBytes;
                totalFrames = slice.DurationMs == 0 ? available : Math.Min(available, AudioSlice.Frames(slice.DurationMs, rate));
                remaining = totalFrames * frameBytes;
                fadeInFrames = Math.Min(totalFrames, AudioSlice.Frames(slice.FadeInMs, rate));
                fadeOutFrames = Math.Min(totalFrames, AudioSlice.Frames(slice.FadeOutMs, rate));
                block = new byte[(format.Rate / 20) * format.Align];
                Check(waveOutOpen(out output, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
                foreach (var b in buffers)
                {
                    b.Data = Marshal.AllocHGlobal(block.Length);
                    b.Header = Marshal.AllocHGlobal((int)HeaderSize);
                }
                Poll(0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        WaveFormat ReadFormat(Stream input, out long dataSize)
        {
            using var reader = new BinaryReader(input, Encoding.ASCII, true);
            string invalid = english ? "Use a mono or stereo PCM16 WAV file" : "需要标准单声道或双声道 PCM16 WAV";
            if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException(invalid); // RIFF
            long end = 8L + reader.ReadUInt32();
            if (end > input.Length || reader.ReadUInt32() != 0x45564157) throw new InvalidDataException(invalid); // WAVE
            WaveFormat fmt = default;
            while (input.Position + 8 <= end)
            {
                uint id = reader.ReadUInt32(), size = reader.ReadUInt32();
                long next = input.Position + size + (size & 1);
                if (next > end) throw new InvalidDataException(invalid);
                if (id == 0x20746D66 && size >= 16) // fmt
                {
                    fmt.Tag = reader.ReadUInt16();
                    fmt.Channels = reader.ReadUInt16();
                    fmt.Rate = reader.ReadUInt32();
                    fmt.ByteRate = reader.ReadUInt32();
                    fmt.Align = reader.ReadUInt16();
                    fmt.Bits = reader.ReadUInt16();
                    if (fmt.Tag != 1 || fmt.Channels < 1 || fmt.Channels > 2 || fmt.Bits != 16 ||
                        fmt.Rate < 8000 || fmt.Rate > 192000 || fmt.Align != 2 * fmt.Channels ||
                        fmt.ByteRate != fmt.Rate * fmt.Align) throw new InvalidDataException(invalid);
                }
                if (id == 0x61746164 && fmt.Align != 0 && size > 0 && size % fmt.Align == 0) // data
                {
                    dataSize = size;
                    return fmt;
                }
                input.Position = next;
            }
            throw new InvalidDataException(invalid);
        }

        public bool Poll(float deltaSeconds)
        {
            if (stopped) return true;
            // Reuse buffers in source order, even if several finish between two frames.
            for (int n = 0; n < buffers.Length; ++n)
            {
                Buffer b = buffers[cursor];
                if (b.Prepared)
                {
                    if ((Marshal.ReadInt32(b.Header, FlagsOffset) & 1) == 0) return false; // WHDR_DONE
                    Check(waveOutUnprepareHeader(output, b.Header, HeaderSize));
                    b.Prepared = false;
                }
                if (remaining > 0) Submit(b);
                cursor = (cursor + 1) % buffers.Length;
            }
            foreach (var b in buffers) if (b.Prepared) return false;
            return remaining == 0;
        }

        void Submit(Buffer b)
        {
            int count = (int)Math.Min(block.Length, remaining);
            for (int read = 0; read < count;)
            {
                int bytes = stream.Read(block, read, count - read);
                if (bytes == 0) throw new EndOfStreamException();
                read += bytes;
            }
            remaining -= count;
            // Apply preview gain to our own PCM only, never to the system or device mixer.
            float amplitude = Math.Min(1f, Math.Max(0f, gain()));
            for (int frame = 0; frame < count; frame += frameBytes, sampleFrame++)
            {
                float level = amplitude * AudioSlice.Envelope(sampleFrame, totalFrames, fadeInFrames, fadeOutFrames);
                for (int i = frame; i < frame + frameBytes; i += 2)
                {
                    short value = unchecked((short)(block[i] | (block[i + 1] << 8)));
                    short scaled = (short)(value * level);
                    block[i] = unchecked((byte)scaled);
                    block[i + 1] = unchecked((byte)(scaled >> 8));
                }
            }
            Marshal.Copy(block, 0, b.Data, count);
            Marshal.StructureToPtr(new WaveHeader { Data = b.Data, Length = (uint)count }, b.Header, false);
            Check(waveOutPrepareHeader(output, b.Header, HeaderSize));
            b.Prepared = true;
            Check(waveOutWrite(output, b.Header, HeaderSize));
        }

        public void Stop(int fadeMs)
        {
            // A source audition has no Wwise fade envelope. End immediately and drain native buffers.
            if (!stopped && output != IntPtr.Zero) Check(waveOutReset(output));
            stopped = true;
        }

        public void Dispose()
        {
            stream.Dispose();
            if (output == IntPtr.Zero) return;
            Stop(0);
            foreach (Buffer b in buffers)
            {
                if (b.Prepared) Check(waveOutUnprepareHeader(output, b.Header, HeaderSize));
                b.Prepared = false;
                if (b.Data != IntPtr.Zero) Marshal.FreeHGlobal(b.Data);
                if (b.Header != IntPtr.Zero) Marshal.FreeHGlobal(b.Header);
                b.Data = b.Header = IntPtr.Zero;
            }
            Check(waveOutClose(output));
            output = IntPtr.Zero;
        }

        void Check(uint result)
        {
            if (result != 0) throw new IOException((english ? "Windows PCM device error " : "Windows PCM 音频设备错误 ") + result);
        }
    }
}
#endif
