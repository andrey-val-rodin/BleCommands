using BleCommands.Core.Exceptions;
using BleCommands.Windows;
using System.Reflection;

namespace BleCommands.IntegrationTests.Windows
{
    /// <summary>
    /// These tests use real device called Rotating Table:
    /// <see href="https://table-360.ru/">https://table-360.ru/</see>
    /// </summary>
    [Collection("IntegrationTests.Windows")]
    public class DeviceTests(Fixture fixture) : IDisposable
    {
        private readonly List<IDisposable> _disposableObjects = [];

        private Fixture Fixture { get; } = fixture;

        [Fact]
        public async Task ConnectAsync_SecondCall_ThrowsInvalidOperationException()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await Fixture.Device.ConnectAsync(TestContext.Current.CancellationToken);
            });
            Assert.Equal("Device has already been connected.", exception.Message);
        }

        [Fact]
        public async Task ConnectAsync_NonExistentBluetoothAddress_Exception()
        {
            // Arrange
            var device = new Device(bluetoothAddress: 0);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<DeviceException>(async () =>
            {
                await device.ConnectAsync(TestContext.Current.CancellationToken);
            });

            Assert.Equal(
                "Unable to find the device identified by bluetooth address 0. This occurs especially often if the device is not paired and is not found in the system cache.",
                exception.Message);
        }

        [Fact]
        public async Task FindDeviceAndConnect_Success()
        {
            using var device = await BleScanner.FindDeviceAsync("Rotating Table");
            RegisterDisposableObject(device);
            await device.ConnectAsync(TestContext.Current.CancellationToken);
            Assert.True(device.IsConnected);
            /*
             * If Assert.IsTrue fails, then instead of checking the connection status immediately,
             * you should use the following code:
            var timeout = TimeSpan.FromSeconds(5);
            var start = DateTime.UtcNow;

            while (!device.IsConnected && DateTime.UtcNow - start < timeout)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            if (!device.IsConnected)
                throw new TimeoutException("Device did not connect within timeout");
            */

            var services = await device.GetServicesAsync(TestContext.Current.CancellationToken);

            Assert.NotNull(services);
            Assert.Equal(3, services.Count);
            Assert.Contains(services, s => s.Id == new Guid("00001801-0000-1000-8000-00805f9b34fb"));
            Assert.Contains(services, s => s.Id == new Guid("00001800-0000-1000-8000-00805f9b34fb"));
            Assert.Contains(services, s => s.Id == new Guid("0000ffe0-0000-1000-8000-00805f9b34fb"));

            // Register children to ensure they are all disposed
            foreach (var service in services)
            {
                RegisterDisposableObject(service);
                if (service.Id == new Guid("0000ffe0-0000-1000-8000-00805f9b34fb"))
                    continue; // otherwise we will get Access Denied

                var characteristics = await service.GetCharacteristicsAsync(
                    TestContext.Current.CancellationToken);
                Assert.NotNull(characteristics);

                foreach (var characteristic in characteristics)
                {
                    RegisterDisposableObject(characteristic);
                }
            }
        }

        [Fact]
        public async Task GetServices_Success()
        {
            var device = Fixture.Device;
            var services = await device.GetServicesAsync(TestContext.Current.CancellationToken);

            Assert.NotNull(services);
            Assert.Equal(3, services.Count);
            Assert.Contains(services, s => s.Id == new Guid("00001801-0000-1000-8000-00805f9b34fb"));
            Assert.Contains(services, s => s.Id == new Guid("00001800-0000-1000-8000-00805f9b34fb"));
            Assert.Contains(services, s => s.Id == Fixture.ServiceUuid);
        }

        [Fact]
        public async Task GetService_NonExistentService_ReturnsNull()
        {
            var device = Fixture.Device;
            var service = await device.GetServiceAsync(
                new Guid("00000000-0000-0000-0000-000000000001"), TestContext.Current.CancellationToken);

            Assert.Null(service);
        }

        [Fact]
        public async Task GetCharacteristics_Success()
        {
            var device = Fixture.Device;
            var service = await device.GetServiceAsync(Fixture.ServiceUuid, TestContext.Current.CancellationToken);
            Assert.NotNull(service);
            var characteristics = await service.GetCharacteristicsAsync(TestContext.Current.CancellationToken);

            Assert.NotNull(characteristics);
            Assert.Equal(2, characteristics.Count);
            Assert.Contains(characteristics, c => c.Id == Fixture.UpdatesCharacteristicUuid);
            Assert.Contains(characteristics, c => c.Id == Fixture.WriteCharacteristicUuid);
        }

        [Fact]
        public async Task GetCharacteristic_NonExistentCharacteristic_ReturnsNull()
        {
            var device = Fixture.Device;
            var service = await device!.GetServiceAsync(Fixture.ServiceUuid, TestContext.Current.CancellationToken);
            var characteristic = await service!.GetCharacteristicAsync(
                new Guid("00000000-0000-0000-0000-000000000001"), TestContext.Current.CancellationToken);

            Assert.Null(characteristic);
        }

        [Fact]
        public async Task ConnectToKnownDevice_Success()
        {
            using var device = new Device(Fixture.MacAddress);
            RegisterDisposableObject(device);
            await device.ConnectAsync(TestContext.Current.CancellationToken);
            Assert.True(device.IsConnected);
            /*
             * If Assert.IsTrue fails, then instead of checking the connection status immediately,
             * you should use the following code:
            var timeout = TimeSpan.FromSeconds(5);
            var start = DateTime.UtcNow;

            while (!device.IsConnected && DateTime.UtcNow - start < timeout)
            {
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }

            if (!device.IsConnected)
                throw new TimeoutException("Device did not connect within timeout");
            */
        }

        [Fact]
        public async Task GetStatusConcurrently_Success()
        {
            const int ThreadCount = 5;
            List<Task<string?>> tasks = [];
            async Task<string?> TaskProcAsync()
            {
                var response = await Fixture.BleTransport.SendCommandAsync(
                    "STATUS", TestContext.Current.CancellationToken);
                return response;
            }

            for (int i = 0; i < ThreadCount; i++)
            {
                tasks.Add(TaskProcAsync());
            }

            await Task.WhenAll(tasks);

            foreach (var task in tasks)
            {
                Assert.Equal("READY", await task);
            }
        }

        private void RegisterDisposableObject(IDisposable obj)
        {
            ArgumentNullException.ThrowIfNull(obj, nameof(obj));
            _disposableObjects.Add(obj);
        }

        private static void VerifyDisposeWasCalled(object obj)
        {
            //TestContext.Current.AddWarning($"VerifyDisposeWasCalled");
            var type = obj.GetType();

            var disposedField = type.GetField("_disposed",
                BindingFlags.NonPublic | BindingFlags.Instance);

            var value = disposedField?.GetValue(obj);
            if (value != null)
            {
                var isDisposed = (bool)value;
                Assert.True(isDisposed, $"The {type.Name} object was not disposed");
            }
            else
            {
                if (obj is IDisposable)
                {
                    Assert.Fail($"The {type.Name} object implements IDisposable, " +
                        "but the _disposed field was not found.");
                }
            }
        }

        public void Dispose()
        {
            foreach (var obj in _disposableObjects)
            {
                VerifyDisposeWasCalled(obj);
            }

            GC.SuppressFinalize(this);
        }
    }
}
