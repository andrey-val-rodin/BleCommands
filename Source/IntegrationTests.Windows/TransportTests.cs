using BleCommands.Core.Events;

namespace BleCommands.IntegrationTests.Windows
{
    [Collection("IntegrationTests.Windows")]
    public class TransportTests(Fixture fixture)
    {
        private Fixture Fixture { get; } = fixture;

        private RotatingTableTransport BleTransport => Fixture.BleTransport;

        [Fact]
        public async Task StartAsync_SecondCall_DoesNothing()
        {
            Assert.True(BleTransport.IsStarted);

            await BleTransport.StartAsync(TestContext.Current.CancellationToken);

            Assert.True(BleTransport.IsStarted, "BleTransport is still running.");
        }

        [Fact]
        public async Task SendCommandAsync_Status_ValidResponse()
        {
            Assert.Equal("READY", await BleTransport.SendCommandAsync("STATUS", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task SendCommandAsync_InsufficientTimeout_Null()
        {
            var oldTimeout = BleTransport.ResponseTimeout;
            var tcs = new TaskCompletionSource<bool>();
            void Handler(object? sender, TextEventArgs args)
            {
                tcs.SetResult(true);
            }

            try
            {
                BleTransport.ResponseTimeout = TimeSpan.FromMilliseconds(1);
                // In real device Rotating Table Listening and Response characteristics are identical,
                // so we can control receiving via ListeningTokenReceived event
                BleTransport.ListeningTokenReceived += Handler;

                var exception = await Assert.ThrowsAsync<TimeoutException>(async () =>
                    await BleTransport.SendCommandAsync("STATUS", TestContext.Current.CancellationToken));
                Assert.Equal("Device did not respond to command 'STATUS' within 1 ms.", exception.Message);
            }
            finally
            {
                // Wait until we receive an actual response
                await tcs.Task;

                BleTransport.ListeningTokenReceived -= Handler;
                BleTransport.ResponseTimeout = oldTimeout;
            }
        }

        [Fact]
        public async Task ListeningIsInProgress_RotateTable_ReceiveTokens()
        {
            Assert.Equal("OK", await BleTransport.SendCommandAsync("RUN FM", TestContext.Current.CancellationToken));
            var tokens = new List<string>();
            var tcs = new TaskCompletionSource<bool>();
            void Handler(object? sender, TextEventArgs args)
            {
                tokens.Add(args.Text);
                if (args.Text == "MOVERR")
                    tcs.SetResult(false); // Is Rotating Table turned on?
                else if (args.Text == "ENDSTEP")
                    tcs.TrySetResult(true);
            }

            void TimeoutHandler(object? sender, System.Timers.ElapsedEventArgs e)
            {
                tcs.TrySetResult(false); // Listening timeout
            }

            try
            {
                BleTransport.ListeningTokenReceived += Handler;
                BleTransport.ListeningTimeoutElapsed += TimeoutHandler;
                BleTransport.StartListening(TimeSpan.FromSeconds(3));
                await BleTransport.SendCommandAsync("FM 1", TestContext.Current.CancellationToken);
                var result = await tcs.Task;
                await Fixture.StopTableAsync();
                Assert.True(result, "MOVERR. Is Rotating Table turned on?");
                Assert.Contains(tokens, s => s.StartsWith("POS"));
                Assert.Equal("READY", await BleTransport.SendCommandAsync("STATUS", TestContext.Current.CancellationToken));
            }
            finally
            {
                BleTransport.StopListening();
                BleTransport.ListeningTokenReceived -= Handler;
                BleTransport.ListeningTimeoutElapsed -= TimeoutHandler;
                BleTransport.StopListening();
            }
        }
    }
}
