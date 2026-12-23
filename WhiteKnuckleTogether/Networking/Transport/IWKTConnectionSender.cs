using Steamworks.Data;

namespace WhiteKnuckleTogether {
    internal interface IWKTConnectionSender {
        void Send(Connection connection, byte[] data, int length, SendType sendType);
        void Close(Connection connection, bool linger, string reason);
    }
}
