using BleCommands.Windows;

namespace BleCommands.Tests.Windows
{
    public class BleScannerTests
    {
        [Fact]
        public async Task FindDeviceAsync_DeviceNameIsNull_ArgumentNullException()
        {
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
                await BleScanner.FindDeviceAsync(null!);
            });
            Assert.Equal("deviceName", exception.ParamName);
        }

        [Fact]
        public async Task FindDeviceAsync_DeviceNameIsEmpty_ArgumentNullException()
        {
            var exception = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
                await BleScanner.FindDeviceAsync(string.Empty);
            });
            Assert.Equal("deviceName", exception.ParamName);
        }

        [Fact]
        public async Task FindDeviceAsync_TimeSpanIsZero_ArgumentOutOfRangeException()
        {
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            {
                await BleScanner.FindDeviceAsync(
                    "Some device", TimeSpan.Zero, TestContext.Current.CancellationToken);
            });
            Assert.Equal("timeout", exception.ParamName);
        }

        [Fact]
        public async Task FindDeviceAsync_TimeSpanIsNegative_ArgumentOutOfRangeException()
        {
            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            {
                await BleScanner.FindDeviceAsync(
                    "Some device", TimeSpan.Zero - TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            });
            Assert.Equal("timeout", exception.ParamName);
        }
    }
}
