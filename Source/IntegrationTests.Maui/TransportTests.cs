using BleCommands.Core.Events;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace IntegrationTests.Maui
{
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    public class TransportTests
    {
        public TestContext TestContext { get; set; }

        private static RotatingTableTransport BleTransport => Fixture.BleTransport ?? throw new InvalidOperationException();

        [TestMethod]
        public async Task StartAsync_SecondCall_DoesNothing()
        {
            Assert.IsTrue(BleTransport.IsStarted);

            await BleTransport.StartAsync(TestContext.CancellationToken);

            Assert.IsTrue(BleTransport.IsStarted, "BleTransport is still running.");
        }

        [TestMethod]
        public async Task SendCommandAsync_Status_ValidResponse()
        {
            Assert.AreEqual("READY", await BleTransport.SendCommandAsync("STATUS", TestContext.CancellationToken));
        }

        [TestMethod]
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
                    await BleTransport.SendCommandAsync("STATUS", TestContext.CancellationToken));
                Assert.AreEqual("Device did not respond to command 'STATUS' within 1 ms.", exception.Message);
            }
            finally
            {
                // Wait until we receive an actual response
                await tcs.Task;

                BleTransport.ListeningTokenReceived -= Handler;
                BleTransport.ResponseTimeout = oldTimeout;
            }
        }

        [TestMethod]
        public async Task ListeningIsInProgress_RotateTable_ReceiveTokens()
        {
            Assert.AreEqual("OK", await BleTransport.SendCommandAsync("RUN FM", TestContext.CancellationToken));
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
                await BleTransport.SendCommandAsync("FM 1", TestContext.CancellationToken);
                var result = await tcs.Task;
                await Fixture.StopTableAsync();
                Assert.IsTrue(result, "MOVERR. Is Rotating Table turned on?");
                Assert.Contains(s => s.StartsWith("POS"), tokens);
                Assert.AreEqual("READY", await BleTransport.SendCommandAsync("STATUS", TestContext.CancellationToken));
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
