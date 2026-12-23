using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WhiteKnuckleTogether {
    internal static class WKTOpus {
        public const string LIBRARY = "opus";
        public const int OK = 0;
        public const int APPLICATION_VOIP = 2048;
        public const int SET_BITRATE = 4002;
        public const int SET_MAX_BANDWIDTH = 4004;
        public const int SET_COMPLEXITY = 4010;
        public const int SET_INBAND_FEC = 4012;
        public const int SET_PACKET_LOSS_PERC = 4014;
        public const int SET_SIGNAL = 4024;
        public const int SIGNAL_VOICE = 3001;
        public const int BANDWIDTH_FULLBAND = 1105;
        private static bool s_loaded;

        public static bool TryLoad(out string error) {
            error = string.Empty;
            if (s_loaded) return true;
            var directory = Path.GetDirectoryName(typeof(WKTOpus).Assembly.Location) ?? string.Empty;
            var path = Path.Combine(directory, LIBRARY + ".dll");
            if (!File.Exists(path)) {
                error = "missing " + path;
                return false;
            }
            if (LoadLibrary(path) == IntPtr.Zero) {
                error = $"could not load {path} (error {Marshal.GetLastWin32Error()})";
                return false;
            }
            s_loaded = true;
            return true;
        }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        public static extern EncoderHandle opus_encoder_create(int sampleRate, int channels, int application, out int error);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        public static extern int opus_encode_float(EncoderHandle encoder, float[] pcm, int frameSize, byte[] data, int maxDataBytes);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        public static extern int opus_encoder_ctl(EncoderHandle encoder, int request, int value);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        private static extern void opus_encoder_destroy(IntPtr encoder);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        public static extern DecoderHandle opus_decoder_create(int sampleRate, int channels, out int error);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        public static extern int opus_decode_float(DecoderHandle decoder, byte[]? data, int length, float[] pcm, int frameSize, int decodeFec);

        [DllImport(LIBRARY, CallingConvention = CallingConvention.Cdecl)]
        private static extern void opus_decoder_destroy(IntPtr decoder);

        public sealed class EncoderHandle : SafeHandleZeroOrMinusOneIsInvalid {
            public EncoderHandle() : base(true) { }

            protected override bool ReleaseHandle() {
                opus_encoder_destroy(handle);
                return true;
            }
        }

        public sealed class DecoderHandle : SafeHandleZeroOrMinusOneIsInvalid {
            public DecoderHandle() : base(true) { }

            protected override bool ReleaseHandle() {
                opus_decoder_destroy(handle);
                return true;
            }
        }
    }
}
