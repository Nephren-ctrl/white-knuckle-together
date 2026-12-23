using System;

namespace WhiteKnuckleTogether {
    internal sealed class WKTVoiceEncoder : IDisposable {
        public const int EXPECTED_LOSS_PERCENT = 5;
        public const int COMPLEXITY = 10;
        private readonly WKTOpus.EncoderHandle m_encoder;

        public WKTVoiceEncoder() {
            if (!WKTOpus.TryLoad(out var loadError))
                throw new InvalidOperationException("libopus is unavailable: " + loadError);
            m_encoder = WKTOpus.opus_encoder_create(WKTVoiceConsts.SAMPLE_RATE, 1, WKTOpus.APPLICATION_VOIP, out var error);
            if (error != WKTOpus.OK || m_encoder.IsInvalid)
                throw new InvalidOperationException($"Could not create an Opus encoder (error {error}).");
            Set(WKTOpus.SET_BITRATE, WKTVoiceConsts.BITRATE);
            Set(WKTOpus.SET_MAX_BANDWIDTH, WKTOpus.BANDWIDTH_FULLBAND);
            Set(WKTOpus.SET_INBAND_FEC, 1);
            Set(WKTOpus.SET_PACKET_LOSS_PERC, EXPECTED_LOSS_PERCENT);
            Set(WKTOpus.SET_SIGNAL, WKTOpus.SIGNAL_VOICE);
            Set(WKTOpus.SET_COMPLEXITY, COMPLEXITY);
        }

        public int Encode(float[] frame, byte[] packet) {
            var length = WKTOpus.opus_encode_float(m_encoder, frame, WKTVoiceConsts.FRAME_SAMPLES, packet, packet.Length);
            return length > 0 ? length : 0;
        }

        public void Dispose() => m_encoder.Dispose();

        private void Set(int request, int value) {
            var result = WKTOpus.opus_encoder_ctl(m_encoder, request, value);
            if (result != WKTOpus.OK)
                throw new InvalidOperationException($"Opus refused setting {request} = {value} (error {result}).");
        }
    }

    internal sealed class WKTVoiceDecoder : IDisposable {
        private readonly WKTOpus.DecoderHandle m_decoder;

        public WKTVoiceDecoder() {
            if (!WKTOpus.TryLoad(out var loadError))
                throw new InvalidOperationException("libopus is unavailable: " + loadError);
            m_decoder = WKTOpus.opus_decoder_create(WKTVoiceConsts.SAMPLE_RATE, 1, out var error);
            if (error != WKTOpus.OK || m_decoder.IsInvalid)
                throw new InvalidOperationException($"Could not create an Opus decoder (error {error}).");
        }

        public int Decode(byte[] packet, int length, float[] frame) => Decode(packet, length, frame, false);

        public int DecodeFromNext(byte[] nextPacket, int length, float[] frame) => Decode(nextPacket, length, frame, true);

        public int Conceal(float[] frame) => Decode(null, 0, frame, false);

        public void Dispose() => m_decoder.Dispose();

        private int Decode(byte[]? packet, int length, float[] frame, bool fec) {
            var samples = WKTOpus.opus_decode_float(m_decoder, packet, length, frame, WKTVoiceConsts.FRAME_SAMPLES, fec ? 1 : 0);
            return samples > 0 ? samples : 0;
        }
    }
}
