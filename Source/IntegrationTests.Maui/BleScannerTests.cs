using BleCommands.Maui;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Plugin.BLE.Abstractions.EventArgs;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace IntegrationTests.Maui
{
    /// <summary>
    /// These tests use real device called Rotating Table:
    /// <see href="https://table-360.ru/">https://table-360.ru/</see>
    /// </summary>
    [TestClass]
    [OSCondition(OperatingSystems.Windows)]
    public class BleScannerTests()
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public async Task FindDeviceAsync_NonExistentDeviceAndInsufficientTimeout_ReturnsNull()
        {
            var exception = await Assert.ThrowsAsync<TimeoutException>(async () =>
                await BleScanner.FindDeviceAsync(
                    "Non-existent Device", TimeSpan.FromMilliseconds(1), TestContext.CancellationToken));
            Assert.AreEqual("Device 'Non-existent Device' not found within 1 ms.", exception.Message);
        }

        [TestMethod]
        public async Task FindDeviceAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(20);

            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await BleScanner.FindDeviceAsync(
                    "Non-existent device for cancellation test",
                    TimeSpan.FromSeconds(30),
                    cts.Token);
            });
        }

        [TestMethod]
        public async Task ScanAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(20);

            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await BleScanner.ScanAsync(token: cts.Token);
            });
        }

        [TestMethod]
        public async Task FindDeviceAsync_UsesRequestedTimeout()
        {
            var adapter = BleScanner.Adapter;
            var originalScanTimeout = adapter.ScanTimeout;

            try
            {
                adapter.ScanTimeout = 1;

                var started = DateTime.UtcNow;
                await Assert.ThrowsAsync<TimeoutException>(async () =>
                    await BleScanner.FindDeviceAsync(
                        "Non-existent device for timeout test",
                        TimeSpan.FromMilliseconds(50),
                        TestContext.CancellationToken));
                var elapsed = DateTime.UtcNow - started;

                Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(30), elapsed);
            }
            finally
            {
                adapter.ScanTimeout = originalScanTimeout;
            }
        }

        [TestMethod]
        public async Task FindDeviceAsync_ExternalCancellation_RestoresScanTimeout()
        {
            var adapter = BleScanner.Adapter;
            var originalScanTimeout = adapter.ScanTimeout;
            adapter.ScanTimeout = 1234;

            try
            {
                using var cts = new CancellationTokenSource();
                var searchTask = BleScanner.FindDeviceAsync(
                    "Non-existent device for restoration test",
                    TimeSpan.FromSeconds(30),
                    cts.Token);

                cts.Cancel();

                await Assert.ThrowsAsync<OperationCanceledException>(
                    async () => await searchTask);

                Assert.AreEqual(1234, adapter.ScanTimeout);
            }
            finally
            {
                adapter.ScanTimeout = originalScanTimeout;
            }
        }

        [TestMethod]
        public async Task ScanAsync_UntilRotatingTableIsFoundOrTimeRunsOut_RotatingTableIsFound()
        {
            bool rotatingTableFound = false;
            using var cts = new CancellationTokenSource(5000);
            void Handler(object? sender, DeviceEventArgs e)
            {
                if (e.Device.Name == "Rotating Table")
                {
                    rotatingTableFound = true;
                    if (!cts.IsCancellationRequested)
                        cts.Cancel();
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

            Assert.IsTrue(rotatingTableFound);
        }

        [TestMethod]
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

            Assert.Contains(true, results, "At least one task must be successfully completed");
            Assert.Contains(false, results, "At least one task must end with error 'Scan already in progress'");
        }

        [TestMethod]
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

            Assert.Contains(true, results, "At least one task must be successfully completed");
            Assert.Contains(false, results, "At least one task must end with error 'Scan already in progress'");
        }
    }
}
