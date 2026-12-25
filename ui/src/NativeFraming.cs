using System;
using System.IO;
using System.Text;

namespace USGuard.NativeHost
{
    public static class NativeFraming
    {
        public const int MaxPayload = 4 * 1024 * 1024;

        public static bool ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, offset + read, count - read);
                if (n <= 0) return false;
                read += n;
            }
            return true;
        }

        public static byte[] ReadFrame(Stream stream)
        {
            byte[] header = new byte[4];
            if (!ReadExact(stream, header, 0, 4)) return null;
            int len = BitConverter.ToInt32(header, 0);
            if (len <= 0 || len > MaxPayload) throw new IOException("Invalid frame length: " + len);
            byte[] payload = new byte[len];
            if (!ReadExact(stream, payload, 0, len)) return null;
            return payload;
        }

        public static void WriteFrame(Stream stream, byte[] payload)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            byte[] header = BitConverter.GetBytes(payload.Length);
            stream.Write(header, 0, 4);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        public static void WriteText(Stream stream, string text)
        {
            WriteFrame(stream, Encoding.UTF8.GetBytes(text ?? String.Empty));
        }
    }
}
