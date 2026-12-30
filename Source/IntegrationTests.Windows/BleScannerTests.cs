using BleCommands.Windows;
using BleCommands.Windows.Events;

namespace BleCommands.IntegrationTests.Windows
{
    /// <summary>
    /// These tests use real device called Rotating Table:
    /// <see href="https://table-360.ru/">https://table-360.ru/</see>
    /// </summary>
    [Collection("IntegrationTests.Windows")]
    public class BleScannerTests()
    {
        [Fact]
        public async Task FindDeviceAsync_NonExistentDeviceAndInsufficientTimeout_ReturnsNull()
        {
            var exception = await Assert.ThrowsAnyAsync<TimeoutException>(async () =>
                await BleScanner.FindDeviceAsync(
                    "Non-existent Device", TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken));
            Assert.Equal("Device 'Non-existent Device' not found within 1 ms.", exception.Message);
        }

        [Fact]
        public async Task FindDeviceAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(20);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await BleScanner.FindDeviceAsync(
                    "Non-existent device for cancellation test",
                    TimeSpan.FromSeconds(30),
                    cts.Token);
            });
        }

        [Fact]
        public async Task ScanAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(20);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await BleScanner.ScanAsync(token: cts.Token);
            });
        }

        [Fact]
        public async Task ScanAsync_UntilRotatingTableIsFoundOrTimeRunsOut_RotatingTableIsFound()
        {
            bool rotatingTableFound = false;
            using var cts = new CancellationTokenSource(5000);
            async void Handler(object? sender, DeviceDiscoveredEventArgs e)
            {
                try
                {
                    if (rotatingTableFound || cts.IsCancellationRequested)
                        return;

                    using var device = new Device(e.BluetoothAddress);
                    await device.ConnectAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
                    if (device.Name == "Rotating Table")
                    {
                        rotatingTableFound = true;
                        if (!cts.IsCancellationRequested)
                            cts.Cancel();
                    }
                }
                catch
                {
                    // failed to connect
                }
            }

            try
            {
                BleScanner.DeviceDiscovered += Handler;
                await BleScanner.ScanAsync(token: cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Canceled in handler
            }
            finally
            {
                BleScanner.DeviceDiscovered -= Handler;
            }

            Assert.True(rotatingTableFound);
        }

        [Fact]
        public async Task FindDeviceAsync_MultipleTreads_AllThreadsExecutedCorrectly()
        {
            const int COUNT = 3;

            static async Task<bool> TaskProc()
            {
                try
                {
                    var device = await BleScanner.FindDeviceAsync("Rotating Table");
                    return device != null;
                }
                catch
                {
                    return false;
                }
            }

            var tasks = Enumerable.Range(0, COUNT).Select(_ => TaskProc()).ToArray();
            var results = await Task.WhenAll(tasks);

            Assert.True(results.All(x => x), "All tasks must be successfully completed");
        }

        [Fact]
        public async Task ScanAsync_MultipleTreads_NoExceptions()
        {
            const int COUNT = 3;

            static async Task<bool> TaskProc()
            {
                using var cts = new CancellationTokenSource();
                cts.CancelAfter(50);

                try
                {
                    await BleScanner.ScanAsync(token: cts.Token);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            var tasks = Enumerable.Range(0, COUNT).Select(_ => TaskProc()).ToArray();
            var results = await Task.WhenAll(tasks);

            Assert.True(results.All(x => x), "All tasks must be successfully completed");
        }
    }
}
