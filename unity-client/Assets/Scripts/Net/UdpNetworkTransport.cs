using System;
using System.Net;
using System.Net.Sockets;
using LightWars.Core;

namespace LightWars.Net
{
    /// <summary>
    /// Non-blocking UDP socket transport implementing <see cref="INetworkTransport"/>.
    /// </summary>
    public sealed class UdpNetworkTransport : INetworkTransport
    {
        private Socket _socket;
        private EndPoint _remoteEndPoint;
        private bool _isOpen;

        public bool IsOpen => _isOpen && _socket != null;
        public int LocalPort { get; private set; }

        public bool Open(string remoteHost, int remotePort)
        {
            Close();
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(remoteHost);
                if (addresses == null || addresses.Length == 0)
                {
                    Log.Error("Net", $"DNS resolution returned no addresses for {remoteHost}");
                    return false;
                }

                IPAddress targetIp = addresses[0];
                for (int i = 0; i < addresses.Length; i++)
                {
                    if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                    {
                        targetIp = addresses[i];
                        break;
                    }
                }

                _remoteEndPoint = new IPEndPoint(targetIp, remotePort);
                _socket = new Socket(targetIp.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
                {
                    Blocking = false,
                    ReceiveBufferSize = 65536,
                    SendBufferSize = 65536
                };
                _socket.Bind(new IPEndPoint(
                    targetIp.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any,
                    0));
                _socket.Connect(_remoteEndPoint);
                LocalPort = ((IPEndPoint)_socket.LocalEndPoint).Port;
                _isOpen = true;
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Net", $"UdpNetworkTransport.Open failed: {ex.Message}");
                Close();
                return false;
            }
        }

        public void Close()
        {
            _isOpen = false;
            LocalPort = 0;
            if (_socket != null)
            {
                try { _socket.Close(); } catch { /* ignore */ }
                try { _socket.Dispose(); } catch { /* ignore */ }
                _socket = null;
            }
        }

        public bool Send(byte[] buffer, int length)
        {
            if (!IsOpen || buffer == null || length <= 0) return false;
            try
            {
                int sent = _socket.Send(buffer, 0, length, SocketFlags.None);
                return sent == length;
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
            {
                return false;
            }
            catch (Exception ex)
            {
                Log.Warning("Net", $"UDP send error: {ex.Message}");
                return false;
            }
        }

        public bool TryReceive(byte[] buffer, out int length)
        {
            length = 0;
            if (!IsOpen || buffer == null) return false;
            try
            {
                if (_socket.Available <= 0) return false;
                int received = _socket.Receive(buffer, 0, buffer.Length, SocketFlags.None);
                if (received <= 0) return false;
                length = received;
                return true;
            }
            catch (SocketException ex) when (
                ex.SocketErrorCode == SocketError.WouldBlock ||
                ex.SocketErrorCode == SocketError.ConnectionReset)
            {
                return false;
            }
            catch (Exception ex)
            {
                Log.Warning("Net", $"UDP receive error: {ex.Message}");
                return false;
            }
        }

        public void Dispose()
        {
            Close();
        }
    }
}
