using System;
using WhiteKnuckleTogether.Networking.LiteNetLib;

namespace WhiteKnuckleTogether {
    public static class WKTReaderUtility {
        public static bool TryGetBoundedString(NetDataReader reader, int maxLength, out string result) {
            result = string.Empty;
            if (!reader.TryGetUShort(out var size)) return false;
            if (size == 0) return true;
            var byteCount = size - 1;
            if (reader.AvailableBytes < byteCount) return false;
            if (byteCount > maxLength * 3) return false;
            try {
                var str = NetDataWriter.uTF8Encoding.GetString(reader.RawData, reader.Position, byteCount);
                if (str.Length > maxLength) return false;
                reader.SkipBytes(byteCount);
                result = str;
                return true;
            }
            catch (ArgumentException) {
                return false;
            }
        }
    }
}
