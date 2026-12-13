# Ecng UDP packet processing

Receive UDP datagrams through a packet source and process them asynchronously. Keep socket handling separate from the decoder so that a test source can exercise the same logic.

```shell
dotnet add package Ecng.Net.Udp
```

## Handle a datagram

Implement `IPacketProcessor` and choose the maximum datagram and queue sizes for the feed. In `ProcessNewPacket`, read only the supplied length of the buffer and observe the cancellation token.

Return `true` to continue or `false` to stop. Use an `IUdpPacketSource` to supply a known sequence during tests and check the decoder’s behavior at packet boundaries.

[Source](https://github.com/StockSharp/Ecng/tree/master/Net.Udp) · [Ecng.Net](https://www.nuget.org/packages/Ecng.Net) · [Ecng.IO](https://www.nuget.org/packages/Ecng.IO)
