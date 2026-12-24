namespace Ecng.Tests.Net;

using System.Net.WebSockets;

using Ecng.ComponentModel;
using Ecng.Net;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// This suite intentionally exercises the Obsolete synchronous Disconnect wrapper.
[TestClass]
[DoNotParallelize]
[Obsolete("Exercises the Obsolete synchronous Disconnect wrapper and PreProcess2 hook")]
public class WebSocketClientTests : BaseTestClass
{
	private static Action<string, object> Log(string tag)
		=> (fmt, arg) => Debug.WriteLine($"[{tag}] " + (fmt ?? string.Empty).Put(arg));

	private sealed class LocalWebSocketEchoServer(IHost host, string url) : AsyncDisposable
	{
		private readonly IHost _host = host ?? throw new ArgumentNullException(nameof(host));

		public string Url { get; } = url.ThrowIfEmpty(nameof(url));

        public static async Task<LocalWebSocketEchoServer> StartAsync(CancellationToken cancellationToken = default)
		{
			var builder = WebApplication.CreateBuilder();
			builder.Logging.ClearProviders();

			builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));

			var app = builder.Build();

			app.UseWebSockets();

			app.Map("/ws", async context =>
			{
				if (!context.WebSockets.IsWebSocketRequest)
				{
					context.Response.StatusCode = StatusCodes.Status400BadRequest;
					return;
				}

				using var webSocket = await context.WebSockets.AcceptWebSocketAsync();

				var buffer = new byte[16 * 1024];
				var segment = new ArraySegment<byte>(buffer);

				try
				{
					while (webSocket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
					{
						var result = await webSocket.ReceiveAsync(segment, context.RequestAborted);

						if (result.MessageType == WebSocketMessageType.Close)
						{
							try
							{
								await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
							}
							catch
							{
							}

							break;
						}

						var messageType = result.MessageType;

						using var ms = new MemoryStream();
						ms.Write(buffer, 0, result.Count);

						while (!result.EndOfMessage && !context.RequestAborted.IsCancellationRequested)
						{
							result = await webSocket.ReceiveAsync(segment, context.RequestAborted);
							ms.Write(buffer, 0, result.Count);
						}

						var payload = ms.ToArray();
						await webSocket.SendAsync(new ArraySegment<byte>(payload), messageType, endOfMessage: true, context.RequestAborted);
					}
				}
				catch (OperationCanceledException)
				{
				}
				catch (WebSocketException)
				{
				}
				catch (IOException)
				{
				}
			});

			await app.StartAsync(cancellationToken);

			var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
			addresses.AssertNotNull();

			var httpAddress = addresses.Addresses.FirstOrDefault();
			httpAddress.IsEmpty().AssertFalse("Failed to get local server address.");

			var httpUri = new Uri(httpAddress, UriKind.Absolute);
			var wsUri = new UriBuilder(httpUri)
			{
				Scheme = "ws",
				Port = httpUri.Port,
				Path = "/ws",
			}.Uri.ToString();

			return new LocalWebSocketEchoServer(app, wsUri);
		}

		protected override async ValueTask DisposeManaged()
		{
			try
			{
				await _host.StopAsync(TimeSpan.FromSeconds(5));
			}
			catch
			{
			}

			_host.Dispose();
		}
	}

	private static async Task<bool> TrySoftCloseAsync(WebSocketClient client)
	{
		try
		{
			await client.SendOpCode(0x8); // Close opcode
			return true;
		}
		catch
		{
			return false;
		}
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task Connect_Send_Receive_Echo()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var payload = $"echo-test-{Guid.NewGuid():N}";

		var receivedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
		var errorTcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(ex, _) => { if (!errorTcs.Task.IsCompleted) errorTcs.TrySetResult(ex); return default; },
			async (self, msg, token) =>
			{
				var text = msg.AsString();

				if (text?.Contains(payload, StringComparison.Ordinal) == true)
					receivedTcs.TrySetResult(text);

				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue("WebSocket is not connected.");

		await client.SendAsync(payload, cts.Token);

		var completed = await Task.WhenAny(receivedTcs.Task, errorTcs.Task, TimeSpan.FromSeconds(20).Delay(cts.Token));
		if (completed == errorTcs.Task)
			Fail($"WebSocket client error: {errorTcs.Task.Result}");

		receivedTcs.Task.IsCompleted.AssertTrue("Echo was not received in time.");
		var echoed = await receivedTcs.Task;
		// Echo server should return exactly what was sent
		echoed.AssertEqual(payload, $"Echo response should exactly match payload. Got: '{echoed}'");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Init_And_PostConnect_Are_Called_With_Correct_Flags()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var initCount = 0;
		var postConnectFlags = new List<bool>();

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 6;
		client.ReconnectInterval = TimeSpan.FromSeconds(1);
		client.ResendTimeout = TimeSpan.FromMilliseconds(200);
		client.ResendInterval = TimeSpan.FromMilliseconds(100);

		var post2 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		client.Init += _ => { Interlocked.Increment(ref initCount); };
		client.PostConnect += async (reconnect, token) =>
		{
			lock (postConnectFlags)
			{
				postConnectFlags.Add(reconnect);
				if (postConnectFlags.Count >= 2)
					post2.TrySetResult();
			}
			await ValueTask.CompletedTask;
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		if (!await TrySoftCloseAsync(client))
			client.Abort();

		// Wait until PostConnect fired at least twice or timeout
		await Task.WhenAny(post2.Task, TimeSpan.FromSeconds(30).Delay(cts.Token));

		(initCount >= 2).AssertTrue("Init should be called at least twice (initial + reconnect).");
		(postConnectFlags.Count >= 2).AssertTrue("PostConnect should be called at least twice.");
		postConnectFlags[0].AssertFalse("First PostConnect must be initial (reconnect=false).");
		(postConnectFlags.Skip(1).All(f => f)).AssertTrue("Subsequent PostConnect calls must be reconnect=true.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task Disconnect_Raises_Disconnecting_Then_Disconnected()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var states = new ConcurrentQueue<ConnectionStates>();

		using var client = new WebSocketClient(
			url,
			(st, _) => { states.Enqueue(st); return default; },
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 0;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		client.Disconnect();

		var ok = await WaitForStatesAsync(states, () => states.Contains(ConnectionStates.Disconnected), TimeSpan.FromSeconds(15), cts.Token);
		ok.AssertTrue("Did not observe Disconnected after Disconnect().");

		var arr = states.ToArray();
		var idxDisconn = Array.FindIndex(arr, s => s == ConnectionStates.Disconnected);
		var idxDisconnecting = Array.FindIndex(arr, s => s == ConnectionStates.Disconnecting);
		(idxDisconnecting >= 0 && idxDisconnecting < idxDisconn).AssertTrue("Disconnecting should occur before Disconnected.");
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task NegativeSubId_Unsubscribe_Removes_From_Resend()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var subscribePayload = $"sub-{Guid.NewGuid():N}";
		var unsubscribePayload = $"unsub-{Guid.NewGuid():N}";
		var occurrences = 0;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				if (msg.AsString() == subscribePayload)
					Interlocked.Increment(ref occurrences);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		// Register
		await client.SendAsync(subscribePayload, cts.Token, subId: 100);

		var sw0 = Stopwatch.StartNew();
		while (sw0.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 1)
			await Task.Delay(50, cts.Token);
		(Volatile.Read(ref occurrences) >= 1).AssertTrue("Initial echo not received.");

		// Unregister using negative subId
		await client.SendAsync(unsubscribePayload, cts.Token, subId: -100);
		// Trigger resend explicitly: should not increase occurrences further
		var before = Volatile.Read(ref occurrences);
		await client.ResendAsync(cts.Token);

		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(2))
		{
			await Task.Delay(100, cts.Token);
			(Volatile.Read(ref occurrences) == before).AssertTrue("Unsubscribe via negative subId did not remove entry from resend queue.");
		}

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task PreProcess2_Transforms_Incoming_Message()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var marker = Guid.NewGuid().ToString("N");
		var original = $"lower_case_payload:{marker}";
		var transformed = original.ToUpperInvariant();
		var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text?.Contains(marker.ToUpperInvariant(), StringComparison.Ordinal) == true)
					tcs.TrySetResult(text);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.PreProcess2 += (input, output) =>
		{
			var str = input.Span.UTF8();
			var upper = str.ToUpperInvariant();
			var bytes = upper.UTF8();
			bytes.CopyTo(output.Span);
			return bytes.Length;
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(original, cts.Token);
		var received = await Task.WhenAny(tcs.Task, TimeSpan.FromSeconds(15).Delay(cts.Token));
		(received == tcs.Task).AssertTrue("Did not receive transformed message.");
		// Echo + PreProcess2 uppercase transform should produce exactly the transformed payload
		tcs.Task.Result.AssertEqual(transformed, $"Transformed message should exactly match expected.\nActual: {tcs.Task.Result}\nExpected: {transformed}");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task PreProcessAsync_Transforms_Incoming_Message()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var marker = Guid.NewGuid().ToString("N");
		var original = $"lower_case_payload:{marker}";
		var transformed = original.ToUpperInvariant();
		var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text?.Contains(marker.ToUpperInvariant(), StringComparison.Ordinal) == true)
					tcs.TrySetResult(text);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		var gotToken = false;

		client.PreProcessAsync += async (input, output, token) =>
		{
			gotToken = token.CanBeCanceled;

			// an async transform must really be awaited, not run inline
			await Task.Yield();

			var bytes = input.Span.UTF8().ToUpperInvariant().UTF8();
			bytes.CopyTo(output.Span);
			return bytes.Length;
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(original, cts.Token);
		var received = await Task.WhenAny(tcs.Task, TimeSpan.FromSeconds(15).Delay(cts.Token));
		(received == tcs.Task).AssertTrue("Did not receive transformed message.");
		tcs.Task.Result.AssertEqual(transformed, $"Transformed message should exactly match expected.\nActual: {tcs.Task.Result}\nExpected: {transformed}");
		gotToken.AssertTrue("The transform was not given a cancellable token.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task PreProcessAsync_Runs_After_PreProcess2()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var marker = Guid.NewGuid().ToString("N");
		var original = $"payload:{marker}";
		var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text?.Contains(marker, StringComparison.OrdinalIgnoreCase) == true)
					tcs.TrySetResult(text);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		// both hooks are chained, so a client can keep a cheap sync step and add an async one
		client.PreProcess2 += (input, output) =>
		{
			var bytes = ("sync|" + input.Span.UTF8()).UTF8();
			bytes.CopyTo(output.Span);
			return bytes.Length;
		};

		client.PreProcessAsync += async (input, output, token) =>
		{
			await Task.Yield();

			var bytes = ("async|" + input.Span.UTF8()).UTF8();
			bytes.CopyTo(output.Span);
			return bytes.Length;
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(original, cts.Token);
		var received = await Task.WhenAny(tcs.Task, TimeSpan.FromSeconds(15).Delay(cts.Token));
		(received == tcs.Task).AssertTrue("Did not receive transformed message.");
		tcs.Task.Result.AssertEqual($"async|sync|{original}", "The async hook must see what the sync one produced.");

		client.Disconnect();
	}

	/// <summary>
	/// Setting the socket up can need asynchronous work — fetching a token, reading options
	/// from a store — which the synchronous <c>Init</c> handler could only do by blocking.
	/// The async handler must receive the same socket, run after the sync one, and be awaited
	/// to completion before the connection is attempted.
	/// </summary>
	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task InitAsync_IsAwaited_BeforeConnect()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);

		using var client = new WebSocketClient(
			server.Url,
			(_, _) => default,
			(_, _) => default,
			(_, _, _) => default,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		var order = new List<string>();
		ClientWebSocket syncSocket = null;
		ClientWebSocket asyncSocket = null;

		client.Init += ws =>
		{
			syncSocket = ws;
			order.Add("sync");
		};

		client.InitAsync += async (ws, token) =>
		{
			asyncSocket = ws;

			// a real async setup yields, so the client has to await it rather than fire and forget
			await Task.Yield();

			order.Add("async");
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		// Both ran to completion before the socket was connected.
		order.SequenceEqual(new[] { "sync", "async" }).AssertTrue(
			$"Expected the sync handler then the awaited async one, got: [{string.Join(", ", order)}]");

		asyncSocket.AssertNotNull("The async handler was not given the socket.");
		ReferenceEquals(syncSocket, asyncSocket).AssertTrue("Both handlers must see the same socket.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task MulticastAsyncLifecycleHooksAwaitEverySubscriber()
	{
		using var cts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
		cts.CancelAfter(TimeSpan.FromSeconds(45));

		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);

		using var client = new WebSocketClient(
			server.Url,
			(_, _) => default,
			(_, _) => default,
			(_, _, _) => default,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 0;

		var initFirstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var initSecondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseInitFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseInitSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var postFirstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var postSecondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releasePostFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releasePostSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var stateFirstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var stateSecondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseStateFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseStateSecond = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		client.InitAsync += async (_, token) =>
		{
			initFirstEntered.TrySetResult();
			await releaseInitFirst.Task.WaitAsync(token);
		};
		client.InitAsync += async (_, token) =>
		{
			initSecondEntered.TrySetResult();
			await releaseInitSecond.Task.WaitAsync(token);
		};

		client.PostConnect += async (reconnect, token) =>
		{
			reconnect.AssertFalse();
			postFirstEntered.TrySetResult();
			await releasePostFirst.Task.WaitAsync(token);
		};
		client.PostConnect += async (reconnect, token) =>
		{
			reconnect.AssertFalse();
			postSecondEntered.TrySetResult();
			await releasePostSecond.Task.WaitAsync(token);
		};

		((IConnection)client).StateChanged += async (state, token) =>
		{
			if (state != ConnectionStates.Connected)
				return;

			stateFirstEntered.TrySetResult();
			await releaseStateFirst.Task.WaitAsync(token);
		};
		((IConnection)client).StateChanged += async (state, token) =>
		{
			if (state != ConnectionStates.Connected)
				return;

			stateSecondEntered.TrySetResult();
			await releaseStateSecond.Task.WaitAsync(token);
		};

		static async Task assertDoesNotAdvance(Task nextPhase, string message, CancellationToken token)
		{
			var delay = TimeSpan.FromSeconds(1).Delay(token);
			var completed = await Task.WhenAny(nextPhase, delay);
			ReferenceEquals(completed, delay).AssertTrue(message);
		}

		var connect = client.ConnectAsync(cts.Token).AsTask();

		await Task.WhenAll(initFirstEntered.Task, initSecondEntered.Task).WaitAsync(cts.Token);
		releaseInitSecond.TrySetResult();
		await assertDoesNotAdvance(postFirstEntered.Task, "InitAsync must await the first subscriber after the last one completes.", cts.Token);
		releaseInitFirst.TrySetResult();

		await Task.WhenAll(postFirstEntered.Task, postSecondEntered.Task).WaitAsync(cts.Token);
		releasePostSecond.TrySetResult();
		await assertDoesNotAdvance(stateFirstEntered.Task, "PostConnect must await the first subscriber after the last one completes.", cts.Token);
		releasePostFirst.TrySetResult();

		var statesEntered = Task.WhenAll(stateFirstEntered.Task, stateSecondEntered.Task);
		var stateOrConnect = await Task.WhenAny(statesEntered, connect).WaitAsync(cts.Token);

		// ConnectAsync finishing first means Connected was never raised, so neither subscriber will ever be
		// entered. Report the connect outcome instead of awaiting entries that cannot arrive.
		if (ReferenceEquals(stateOrConnect, connect))
		{
			await connect;
			Fail("ConnectAsync completed without raising Connected to both subscribers.");
		}

		await statesEntered;
		releaseStateSecond.TrySetResult();
		await assertDoesNotAdvance(connect, "StateChanged must await the first subscriber after the last one completes.", cts.Token);
		releaseStateFirst.TrySetResult();

		await connect.WaitAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.DisconnectAsync(cts.Token);
	}

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Resend_Timing_Respects_Timeouts()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(80));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var payload1 = $"t1-{Guid.NewGuid():N}";
		var payload2 = $"t2-{Guid.NewGuid():N}";
		var preTimes = new List<DateTime>();

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;
		client.ResendTimeout = TimeSpan.FromMilliseconds(400);
		client.ResendInterval = TimeSpan.FromMilliseconds(200);

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		// Register two commands with pre-callback to timestamp
		await client.SendAsync(payload1, cts.Token, subId: 501, pre: async (id, t) => { preTimes.Add(DateTime.UtcNow); await ValueTask.CompletedTask; });
		await client.SendAsync(payload2, cts.Token, subId: 502, pre: async (id, t) => { preTimes.Add(DateTime.UtcNow); await ValueTask.CompletedTask; });

		// Force reconnect to trigger auto-resend
		if (!await TrySoftCloseAsync(client))
			client.Abort();

		// Wait until two pre-callback timestamps are recorded
		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(20) && preTimes.Count < 2)
			await Task.Delay(100, cts.Token);

		(preTimes.Count >= 2).AssertTrue("Did not observe pre-callbacks for both resend commands.");

		// Validate timings (allow 30% jitter)
		var delta = preTimes[1] - preTimes[0];
		(delta >= TimeSpan.FromMilliseconds(140)).AssertTrue($"ResendInterval too short: {delta}.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(30000, CooperativeCancellation = true)]
	public async Task Connect_Cancellation_Throws_And_No_Leak()
	{
		var url = "ws://127.0.0.1:1/ws";
		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		using var cts = new CancellationTokenSource();
		cts.Cancel();

		await ThrowsExactlyAsync<OperationCanceledException>(async () => await client.ConnectAsync(cts.Token));
		client.IsConnected.AssertFalse();
	}

	[TestMethod]
	[DataRow(false, false)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	[Timeout(30000, CooperativeCancellation = true)]
	public async Task StoppingDuringHandshakeIsNotAReconnectFailure(bool manual, bool reconnect)
	{
		await using var server = await LocalWebSocketEchoServer.StartAsync(CancellationToken);
		using var stop = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
		var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var errors = new ConcurrentQueue<string>();
		var states = new ConcurrentQueue<ConnectionStates>();

		using var client = new WebSocketClient(server.Url,
			(state, _) =>
			{
				states.Enqueue(state);
				if (state is ConnectionStates.Disconnected or ConnectionStates.Failed)
					disconnected.TrySetResult();

				return default;
			},
			(error, _) => { errors.Enqueue(error.Message); return default; },
			(_, _, _) => default, Log("INFO"),
			(format, arg) => errors.Enqueue(format.Put(arg)), null);

		client.ReconnectAttempts = 1;
		client.PostConnect += async (retry, token) =>
		{
			if (retry != reconnect)
				return;

			entered.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, token);
		};

		var pending = client.ConnectAsync(stop.Token).AsTask();
		if (reconnect)
		{
			await pending;
			client.Abort();
		}

		await entered.Task.WaitAsync(CancellationToken);
		// The initial socket was deliberately aborted to force a reconnect.
		errors.Clear();

		if (manual)
			await client.DisconnectAsync(CancellationToken);
		else
			stop.Cancel();

		if (reconnect)
			await disconnected.Task.WaitAsync(CancellationToken);
		else
		{
			try { await pending; }
			catch (OperationCanceledException) { }

			pending.IsCanceled.AssertTrue();
		}

		client.IsConnected.AssertFalse();
		errors.IsEmpty.AssertTrue(string.Join(", ", errors));
		states.Count(s => s == ConnectionStates.Disconnected).AssertEqual(1);
		client.State.AssertEqual(ConnectionStates.Disconnected);
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task Disconnect_Prevents_Sending()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;
		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue("WebSocket is not connected.");

		client.Disconnect();

		await ThrowsExactlyAsync<InvalidOperationException>(async () =>
		{
			await client.SendAsync("after-disconnect", cts.Token);
		});
	}

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Streaming_SendsAndReceives_Batch()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var batch = 20;
		var prefix = $"stream-{Guid.NewGuid():N}-";
		var received = 0;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text != null && text.StartsWith(prefix, StringComparison.Ordinal))
					Interlocked.Increment(ref received);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;
		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		for (var i = 0; i < batch; i++)
			await client.SendAsync(prefix + i, cts.Token);

		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(20) && Volatile.Read(ref received) < batch)
			await Task.Delay(200, cts.Token);

		Volatile.Read(ref received).AreEqual(batch, "Not all streaming messages were echoed.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Resend_Stores_And_Removes_Commands()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var subId = 42L;
		var payload = $"resend-{Guid.NewGuid():N}";
		var occurrences = 0;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text == payload)
					Interlocked.Increment(ref occurrences);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ResendInterval = TimeSpan.FromMilliseconds(50);
		client.ReconnectAttempts = 4;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(payload, cts.Token, subId: subId);

		var sw0 = Stopwatch.StartNew();
		while (sw0.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 1)
			await Task.Delay(100, cts.Token);
		(Volatile.Read(ref occurrences) >= 1).AssertTrue("Initial echo not received.");

		await client.ResendAsync(cts.Token);

		// Wait for echo after resend
		var sw1 = Stopwatch.StartNew();
		while (sw1.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 2)
			await Task.Delay(100, cts.Token);

		var occ1 = Volatile.Read(ref occurrences);
		(occ1 >= 2).AssertTrue("Resend did not echo payload.");

		client.RemoveResend(subId);
		await client.ResendAsync(cts.Token);

		// Wait a bit to ensure no echo comes
		await Task.Delay(500, cts.Token);

		var occ2 = Volatile.Read(ref occurrences);
		occ2.AreEqual(occ1, "Payload was echoed after RemoveResend, expected no change.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Reconnect_Resends_Stored_Commands_IfSupported()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var payload = $"reconnect-{Guid.NewGuid():N}";
		var occurrences = 0;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text == payload)
					Interlocked.Increment(ref occurrences);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;
		client.ResendTimeout = TimeSpan.FromMilliseconds(200);
		client.ResendInterval = TimeSpan.FromMilliseconds(100);

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(payload, cts.Token, subId: 1);

		var sw0 = Stopwatch.StartNew();
		while (sw0.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 1)
			await Task.Delay(100, cts.Token);
		(Volatile.Read(ref occurrences) >= 1).AssertTrue("Initial echo not received.");


		if (!await TrySoftCloseAsync(client))
		{
			Inconclusive("SendOpCode not supported on this runtime, skipping reconnect test.");
			return;
		}

		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(40) && Volatile.Read(ref occurrences) < 2)
			await Task.Delay(200, cts.Token);

		(Volatile.Read(ref occurrences) >= 2).AssertTrue("Resent payload after reconnect was not received.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task HardAbort_Forces_Reconnect_And_Resend()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var payload = $"abort-{Guid.NewGuid():N}";
		var occurrences = 0;

		var states = new ConcurrentQueue<ConnectionStates>();

		using var client = new WebSocketClient(
			url,
			(st, _) => { states.Enqueue(st); return default; },
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text == payload)
					Interlocked.Increment(ref occurrences);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 4;
		client.ResendTimeout = TimeSpan.FromMilliseconds(200);
		client.ResendInterval = TimeSpan.FromMilliseconds(100);

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(payload, cts.Token, subId: 7);

		var sw0 = Stopwatch.StartNew();
		while (sw0.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 1)
			await Task.Delay(100, cts.Token);
		(Volatile.Read(ref occurrences) >= 1).AssertTrue("Initial echo not received.");

		// Force a hard
		client.Abort();

		// Wait for state transitions: Reconnecting -> Restored
		var sawReconnecting = false;
		var sawRestored = false;
		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(40) && !(sawReconnecting && sawRestored))
		{
			while (states.TryDequeue(out var st))
			{
				if (st == ConnectionStates.Reconnecting) sawReconnecting = true;
				if (st == ConnectionStates.Restored) sawRestored = true;
			}
			await Task.Delay(100, cts.Token);
		}

		sawReconnecting.AssertTrue("Did not observe Reconnecting state after abort.");
		sawRestored.AssertTrue("Did not observe Restored state after reconnect.");

		// Ensure resend occurred. To be robust, also trigger an explicit resend
		await client.ResendAsync(cts.Token);
		var waitSw = Stopwatch.StartNew();
		while (waitSw.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 2)
			await Task.Delay(100, cts.Token);
		(Volatile.Read(ref occurrences) >= 2).AssertTrue("Resent payload after hard abort was not received.");

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task States_Sequence_With_Timestamps()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;
		var states = new ConcurrentQueue<(ConnectionStates state, DateTime ts)>();

		using var client = new WebSocketClient(
			url,
			(st, _) => { states.Enqueue((st, DateTime.UtcNow)); return default; },
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 3;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		// Force reconnect via Close opcode if supported, else hard abort
		if (!await TrySoftCloseAsync(client))
			client.Abort();

		// Collect all states while waiting for Restored
		var list = new List<(ConnectionStates, DateTime)>();
		var sawRestored = false;
		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < TimeSpan.FromSeconds(40) && !sawRestored)
		{
			while (states.TryDequeue(out var item))
			{
				list.Add(item);

				if (item.state == ConnectionStates.Restored)
					sawRestored = true;
			}

			await Task.Delay(100, cts.Token);
		}

		sawRestored.AssertTrue("Did not observe Restored state.");

		client.Disconnect();

		// Drain remaining states
		await Task.Delay(300, cts.Token);

		// Collect any remaining states after disconnect
		while (states.TryDequeue(out var s))
			list.Add(s);

		// We expect at least these phases to appear somewhere in order
		static int IndexOfState(IReadOnlyList<(ConnectionStates, DateTime)> l, ConnectionStates st, int start)
		{
			for (var i = start; i < l.Count; i++)
				if (l[i].Item1 == st) return i;
			return -1;
		}

		var i0 = IndexOfState(list, ConnectionStates.Connecting, 0);
		var i1 = IndexOfState(list, ConnectionStates.Connected, i0 < 0 ? 0 : i0);
		var i2 = IndexOfState(list, ConnectionStates.Reconnecting, i1 < 0 ? 0 : i1);
		var i3 = IndexOfState(list, ConnectionStates.Restored, i2 < 0 ? 0 : i2);
		(i0 >= 0 && i1 >= 0 && i2 >= 0 && i3 >= 0 && i0 <= i1 && i1 <= i2 && i2 <= i3).AssertTrue("States order mismatch.");

		for (var i = 1; i < list.Count; i++)
			(list[i].Item2 >= list[i - 1].Item2).AssertTrue("Timestamps are not monotonic.");
	}

	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Reconnect_DoesNotResend_When_AutoResend_Disabled()
	{
		var payload = $"no-resend-{Guid.NewGuid():N}";
		var occurrences = 0;

		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			async (self, msg, token) =>
			{
				var text = msg.AsString();
				if (text == payload)
					Interlocked.Increment(ref occurrences);
				await ValueTask.CompletedTask;
			},
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 3;
		client.DisableAutoResend = true; // critical for this test
		client.ResendTimeout = TimeSpan.FromMilliseconds(200);
		client.ResendInterval = TimeSpan.FromMilliseconds(100);

		var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		client.PostConnect += (reconnect, token) =>
		{
			if (reconnect)
				reconnected.TrySetResult();

			return default;
		};

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		await client.SendAsync(payload, cts.Token, subId: 99);

		var sw0 = Stopwatch.StartNew();
		while (sw0.Elapsed < TimeSpan.FromSeconds(10) && Volatile.Read(ref occurrences) < 1)
			await Task.Delay(100, cts.Token);
		(Volatile.Read(ref occurrences) >= 1).AssertTrue("Initial echo not received.");

		// Force reconnect
		if (!await TrySoftCloseAsync(client))
			client.Abort();

		// Wait for the reconnect itself rather than for a fixed span, so the observation below starts at the
		// moment a resend would have been issued.
		await reconnected.Task.WaitAsync(cts.Token);

		// A resend rides along with the reconnect, so it lands within ResendTimeout (200ms) and is retried every
		// ResendInterval (100ms). Watching an order of magnitude longer than that is enough to catch one.
		var before = Volatile.Read(ref occurrences);
		var sw = Stopwatch.StartNew();

		while (sw.Elapsed < TimeSpan.FromSeconds(3))
		{
			await Task.Delay(100, cts.Token);
			(Volatile.Read(ref occurrences) == before).AssertTrue("Unexpected resend happened with DisableAutoResend=true.");
		}

		client.Disconnect();
	}

	[TestMethod]
	[Timeout(30000, CooperativeCancellation = true)]
	public async Task Connect_Fails_After_ReconnectAttempts_Exhausted()
	{
		var url = "wss://nonexistent.invalid";
		var states = new ConcurrentQueue<ConnectionStates>();

		using var client = new WebSocketClient(
			url,
			(st, _) => { states.Enqueue(st); return default; },
			(_, _) => default,
			async (self, msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		client.ReconnectAttempts = 2;
		client.ReconnectInterval = TimeSpan.FromMilliseconds(200);

		await ThrowsAsync<Exception>(async () => await client.ConnectAsync(CancellationToken.None));

		states.Contains(ConnectionStates.Connected).AssertFalse();
		states.Contains(ConnectionStates.Restored).AssertFalse();
	}

	private static async Task<bool> WaitForStatesAsync(ConcurrentQueue<ConnectionStates> q, Func<bool> predicate, TimeSpan timeout, CancellationToken token)
	{
		var sw = Stopwatch.StartNew();
		while (sw.Elapsed < timeout)
		{
			if (predicate())
				return true;
			await Task.Delay(100, token);
		}
		return predicate();
	}

	[TestMethod]
	[Timeout(60000, CooperativeCancellation = true)]
	public async Task StateChanged_Event_IsCalled()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		await using var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;

		var eventStates = new ConcurrentQueue<ConnectionStates>();

		using var client = new WebSocketClient(
			url,
			(state, _) => { eventStates.Enqueue(state); return default; },
			(_, _) => default,
			async (msg, token) => await ValueTask.CompletedTask,
			Log("INFO"),
			Log("ERROR"),
			null
		);

		((IConnection)client).StateChanged += (state, _) => { eventStates.Enqueue(state); return default; };

		client.ReconnectAttempts = 0;

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		client.Disconnect();

		var ok = await WaitForStatesAsync(eventStates, () => eventStates.Contains(ConnectionStates.Disconnected), TimeSpan.FromSeconds(10), cts.Token);
		ok.AssertTrue("StateChanged event should have fired for Disconnected.");

		eventStates.Contains(ConnectionStates.Connecting).AssertTrue("StateChanged should fire for Connecting.");
		eventStates.Contains(ConnectionStates.Connected).AssertTrue("StateChanged should fire for Connected.");
	}

	/// <summary>
	/// A retry that will be followed by another retry is not a failure to report. Only running out of
	/// attempts is, and the difference is what the error table pays for: one endpoint that went away used
	/// to file a row per attempt, for as long as it stayed away.
	/// </summary>
	[TestMethod]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task RetriesAreNotErrors_OnlyGivingUpIs()
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));

		var server = await LocalWebSocketEchoServer.StartAsync(cts.Token);
		var url = server.Url;

		var errors = new List<string>();
		var infos = new List<string>();

		using var client = new WebSocketClient(
			url,
			(_, _) => default,
			(_, _) => default,
			(_, _, _) => default,
			(fmt, arg) => { lock (infos) infos.Add((fmt ?? string.Empty).Put(arg)); },
			(fmt, arg) => { lock (errors) errors.Add((fmt ?? string.Empty).Put(arg)); },
			null
		);

		client.ReconnectAttempts = 3;
		client.ReconnectInterval = TimeSpan.FromMilliseconds(50);

		await client.ConnectAsync(cts.Token);
		client.IsConnected.AssertTrue();

		lock (errors) errors.Clear();
		lock (infos) infos.Clear();

		// The endpoint goes away for good, so every reconnect attempt fails and the client runs out of them.
		await server.DisposeAsync();
		client.Abort();

		var sw = Stopwatch.StartNew();

		while (sw.Elapsed < TimeSpan.FromSeconds(30))
		{
			lock (errors)
			{
				if (errors.Any(e => e.ContainsIgnoreCase("no attempts left")))
					break;
			}

			await Task.Delay(100, cts.Token);
		}

		string[] takenErrors, takenInfos;
		lock (errors) takenErrors = [.. errors];
		lock (infos) takenInfos = [.. infos];

		var givingUp = takenErrors.Count(e => e.ContainsIgnoreCase("no attempts left"));
		var retried = takenInfos.Count(i => i.ContainsIgnoreCase("attempts left"));

		AreEqual(1, givingUp, takenErrors.JoinN());
		IsTrue(retried >= 1, takenInfos.JoinN());

		// Every retry but the last one is reported as news, not as a fault.
		IsTrue(takenErrors.Count(e => e.ContainsIgnoreCase("attempts left")) == givingUp, takenErrors.JoinN());
	}
}
