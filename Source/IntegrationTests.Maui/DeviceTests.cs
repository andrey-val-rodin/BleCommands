using BleCommands.Core.Exceptions;
using BleCommands.Maui;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Plugin.BLE.Abstractions.Exceptions;
using System;
using System.Collections.Generic;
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
    public class DeviceTests
    {
        public TestContext TestContext { get; set; }

        [TestMethod]
        public async Task ConnectAsync_SecondCall_ThrowsInvalidOperationException()
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await Fixture.Device!.ConnectAsync(TestContext.CancellationToken);
            });
            Assert.AreEqual("Device has already been connected.", exception.Message);
        }

        [TestMethod]
        public async Task ConnectAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            using var device = new Device(Fixture.DeviceUuid);
            using var cts = new CancellationTokenSource();
            cts.CancelAfter(20);

            await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await device.ConnectAsync(cts.Token);
            });
        }

        [TestMethod]
        public async Task ConnectAsync_NonExistentBluetoothAddress_Exception()
        {
            // Arrange
            var device = new Device(Guid.Empty);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<DeviceException>(async () =>
            {
                await device.ConnectAsync(TestContext.CancellationToken);
            });

            Assert.IsInstanceOfType<DeviceConnectionException>(exception.InnerException);
            Assert.AreEqual(
                "[Adapter] Device 00000000-0000-0000-0000-000000000000 not found.",
                exception.InnerException.Message);
        }

        [TestMethod]
        public async Task FindDeviceAndConnect_Success()
        {
            using var device = await BleScanner.FindDeviceAsync("Rotating Table");

            // Do not call ConnectAsync again, as Plugin.BLE will hang in this case
            //await device.ConnectAsync(TestContext.CancellationToken);

            //Assert.IsTrue(device.IsConnected);
            /*
             * If Assert.IsTrue fails, then instead of checking the connection status immediately,
             * you should use the following code:
            var timeout = TimeSpan.FromSeconds(5);
            var start = DateTime.UtcNow;

            while (!device.IsConnected && DateTime.UtcNow - start < timeout)
            {
                await Task.Delay(50, TestContext.CancellationToken);
            }

            if (!device.IsConnected)
                throw new TimeoutException("Device did not connect within timeout");
            */

            var services = await device.GetServicesAsync(TestContext.CancellationToken);

            Assert.IsNotNull(services);
            Assert.HasCount(3, services);
            Assert.Contains(s => s.Id == new Guid("00001801-0000-1000-8000-00805f9b34fb"), services);
            Assert.Contains(s => s.Id == new Guid("00001800-0000-1000-8000-00805f9b34fb"), services);
            Assert.Contains(s => s.Id == new Guid("0000ffe0-0000-1000-8000-00805f9b34fb"), services);

            // Register children to ensure they are all disposed
            foreach (var service in services)
            {
                if (service.Id == new Guid("0000ffe0-0000-1000-8000-00805f9b34fb"))
                    continue; // otherwise we will get Access Denied

                var characteristics = await service.GetCharacteristicsAsync(
                    TestContext.CancellationToken);
                Assert.IsNotNull(characteristics);
            }
        }


        [TestMethod]
        public async Task GetServices_Success()
        {
            var device = Fixture.Device;
            var services = await device!.GetServicesAsync(TestContext.CancellationToken);

            Assert.IsNotNull(services);
            Assert.HasCount(3, services);
            Assert.Contains(s => s.Id == new Guid("00001801-0000-1000-8000-00805f9b34fb"), services);
            Assert.Contains(s => s.Id == new Guid("00001800-0000-1000-8000-00805f9b34fb"), services);
            Assert.Contains(s => s.Id == Fixture.ServiceUuid, services);
        }

        [TestMethod]
        public async Task GetService_NonExistentService_ReturnsNull()
        {
            var device = Fixture.Device;
            var service = await device!.GetServiceAsync(
                new Guid("00000000-0000-0000-0000-000000000001"), TestContext.CancellationToken);

            Assert.IsNull(service);
        }

        [TestMethod]
        public async Task GetCharacteristics_Success()
        {
            var device = Fixture.Device;
            var service = await device!.GetServiceAsync(Fixture.ServiceUuid, TestContext.CancellationToken);
            Assert.IsNotNull(service);
            var characteristics = await service.GetCharacteristicsAsync(TestContext.CancellationToken);

            Assert.IsNotNull(characteristics);
            Assert.HasCount(2, characteristics);
            Assert.Contains(c => c.Id == Fixture.UpdatesCharacteristicUuid, characteristics);
            Assert.Contains(c => c.Id == Fixture.WriteCharacteristicUuid, characteristics);
        }

        [TestMethod]
        public async Task GetCharacteristic_NonExistentCharacteristic_ReturnsNull()
        {
            var device = Fixture.Device;
            var service = await device!.GetServiceAsync(Fixture.ServiceUuid, TestContext.CancellationToken);
            var characteristic = await service!.GetCharacteristicAsync(
                new Guid("00000000-0000-0000-0000-000000000001"), TestContext.CancellationToken);

            Assert.IsNull(characteristic);
        }

        [TestMethod]
        public async Task ConnectToKnownDevice_Success()
        {
            using var device = new Device(Fixture.DeviceUuid);
            await device.ConnectAsync(TestContext.CancellationToken);

            Assert.IsTrue(device.IsConnected);
            /*
             * If Assert.IsTrue fails, then instead of checking the connection status immediately,
             * you should use the following code:
            var timeout = TimeSpan.FromSeconds(5);
            var start = DateTime.UtcNow;

            while (!device.IsConnected && DateTime.UtcNow - start < timeout)
            {
                await Task.Delay(50, TestContext.CancellationToken);
            }

            if (!device.IsConnected)
                throw new TimeoutException("Device did not connect within timeout");
            */
        }

        [TestMethod]
        public async Task GetStatusConcurrently_Success()
        {
            const int ThreadCount = 5;
            List<Task<string?>> tasks = [];
            async Task<string?> TaskProcAsync()
            {
                Assert.IsNotNull(Fixture.BleTransport);
                var response = await Fixture.BleTransport.SendCommandAsync(
                    "STATUS", TestContext.CancellationToken);
                return response;
            }

            for (int i = 0; i < ThreadCount; i++)
            {
                tasks.Add(TaskProcAsync());
            }

            await Task.WhenAll(tasks);

            foreach (var task in tasks)
            {
                Assert.AreEqual("READY", await task);
            }
        }
    }
}
