# NexusServer

NexusServer는 C#/.NET 기반 TCP 네트워크 실험용 솔루션입니다. 핵심 네트워크 라이브러리인 `NexusNetwork`와 이를 사용하는 에코 서버 예제, 가상 클라이언트 예제로 구성되어 있습니다.

## 프로젝트 구성

```text
NexusServer.sln
+-- NexusNetwork/   # TCP 서버/클라이언트 및 패킷 처리 라이브러리
+-- EchoServer/     # NexusNetwork.Server 기반 에코 서버 예제
+-- VirtualAgent/   # NexusNetwork.Client 기반 콘솔 클라이언트 예제
```

### NexusNetwork

`NexusNetwork`는 TCP 통신을 위한 라이브러리 프로젝트입니다.

- `Server`: `SocketAsyncEventArgs` 기반 TCP 서버
- `Session`: 서버 측 클라이언트 연결 단위
- `Packet`: 서버 측 패킷 모델
- `PacketFactory`: 수신 버퍼에서 패킷을 조립하는 내부 파서
- `Client`: `TcpClient` 기반 콘솔 클라이언트용 클라이언트 구현

서버는 연결, 수신 패킷, 연결 종료 이벤트를 내부 큐에 쌓고, 사용자는 주기적으로 큐를 조회하는 방식으로 처리합니다.

### EchoServer

`EchoServer`는 `NexusNetwork.Server`를 사용하는 예제 서버입니다.

- 기본 바인딩: `IPAddress.Any`
- 기본 포트: `30000`
- 최대 연결 수: `10000`
- 세션 수신 버퍼 크기: `1024`
- 처리 루프 목표 FPS: `25`

수신한 패킷의 payload를 UTF-8 문자열로 출력하고, 같은 패킷을 다시 클라이언트로 전송합니다.

### VirtualAgent

`VirtualAgent`는 `NexusNetwork.Client`를 사용하는 콘솔 클라이언트 예제입니다.

- 기본 접속 주소: `127.0.0.1`
- 기본 접속 포트: `30000`
- 콘솔에서 입력한 문자열을 UTF-8 payload로 전송
- 서버 응답을 수신하면 콘솔에 출력

## 요구 사항

- .NET SDK 10.0 이상
- Visual Studio 또는 .NET 10 SDK를 지원하는 IDE
- `dotnet` CLI

프로젝트는 `net10.0`을 대상으로 합니다.

## 빌드

솔루션 루트에서 다음 명령을 실행합니다.

```powershell
dotnet build NexusServer.sln
```

현재 확인된 빌드 결과:

- 경고 0개
- 오류 0개

## 실행

서버를 먼저 실행합니다.

```powershell
dotnet run --project EchoServer\EchoServer.csproj
```

다른 터미널에서 클라이언트를 실행합니다.

```powershell
dotnet run --project VirtualAgent\VirtualAgent.csproj
```

## 서버 사용 흐름

`NexusNetwork.Server`는 `Start()` 호출 후 비동기 accept/receive/send를 내부에서 처리합니다. 애플리케이션 루프에서는 다음 큐를 조회합니다.

```csharp
if (server.AcceptedId(out var acceptId))
{
    Console.WriteLine($"ID: {acceptId} connected");
}

if (server.ReceivedPacket(out var recvId, out var packet))
{
    server.SendPacket(recvId, packet);
}

if (server.DisconnectedId(out var disconnectedId))
{
    Console.WriteLine($"[ID: {disconnectedId}] disconnected");
}
```

## 패킷 형식

현재 서버 측 `Packet`은 다음 형식을 사용합니다.

```text
[4 bytes payload length][payload]
```

- payload length는 big-endian 32-bit 정수입니다.
- 최대 payload 크기는 `2048` bytes입니다.
- `Packet.GetHeader()`가 4-byte length header를 생성합니다.

`NexusNetwork.Client`는 현재 별도 형식을 사용합니다.

```text
[2 bytes payload length][2 bytes packet type][payload]
```

- payload length와 packet type은 big-endian 16-bit 정수입니다.
- 수신 데이터는 `(packetType, payload)` 튜플로 큐에 저장됩니다.

## 현재 주의 사항

`EchoServer`는 서버 측 `Packet` 형식인 4-byte length header를 기준으로 동작하지만, `VirtualAgent`는 2-byte length + 2-byte packet type 형식으로 전송합니다. 따라서 두 예제를 그대로 함께 실행하면 프로토콜이 맞지 않아 정상적인 에코 통신이 되지 않을 수 있습니다.

실제 통신 예제로 사용하려면 다음 중 하나로 형식을 통일해야 합니다.

- `Client.Send()`를 서버의 `[4 bytes payload length][payload]` 형식에 맞게 수정
- `PacketFactory`와 `Packet`을 클라이언트의 `[2 bytes payload length][2 bytes packet type][payload]` 형식에 맞게 수정

## 의존성

`NexusNetwork`는 전송 중인 버퍼 목록 관리를 위해 다음 패키지를 사용합니다.

```xml
<PackageReference Include="Nito.Collections.Deque" Version="1.2.1" />
```

## 라이선스

현재 저장소에는 별도 라이선스 파일이 포함되어 있지 않습니다.
