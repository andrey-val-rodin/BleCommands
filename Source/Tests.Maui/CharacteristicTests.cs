using BleCommands.Core;
using BleCommands.Core.Enums;
using BleCommands.Core.Exceptions;
using BleCommands.Maui;
using Plugin.BLE.Abstractions;

namespace BleCommands.Tests.Maui
{
    public class CharacteristicTests
    {
        [Theory]
        [InlineData(new byte[] { 0x41, 0x42 }, "AB")]
        [InlineData(new byte[] { 0xC3, 0xA9 }, "\u00E9")]
        [InlineData(new byte[] { 0x80 }, "\uFFFD")]
        [InlineData(new byte[] { 0xC3, 0x28 }, "\uFFFD(")]
        [InlineData(new byte[] { 0xC3 }, "\uFFFD")]
        [InlineData(new byte[] { 0xE2, 0x82 }, "\uFFFD")]
        [InlineData(new byte[] { 0xF0, 0x90, 0x80 }, "\uFFFD")]
        [InlineData(new byte[] { 0xC0, 0xAF }, "\uFFFD\uFFFD")]
        [InlineData(new byte[] { 0xE0, 0x80, 0xAF }, "\uFFFD\uFFFD\uFFFD")]
        [InlineData(new byte[] { 0xF0, 0x80, 0x80, 0xAF }, "\uFFFD\uFFFD\uFFFD\uFFFD")]
        [InlineData(new byte[] { 0xED, 0xA0, 0x80 }, "\uFFFD\uFFFD\uFFFD")]
        [InlineData(new byte[] { 0xF4, 0x90, 0x80, 0x80 }, "\uFFFD\uFFFD\uFFFD\uFFFD")]
        [InlineData(new byte[] { 0xF5, 0x80, 0x80, 0x80 }, "\uFFFD\uFFFD\uFFFD\uFFFD")]
        public void ConvertToString_DecodesUtf8AndReplacesInvalidSequences(byte[] value, string expected)
        {
            Assert.Equal(expected, Characteristic.ConvertToString(value));
        }

        [Fact]
        public void ConvertToString_NullValue_ReturnsEmptyString()
        {
            Assert.Equal(string.Empty, Characteristic.ConvertToString(null!));
        }

        [Fact]
        public void Constructor_NullCharacteristic_ArgumentNullException()
        {
            var exception = Assert.Throws<ArgumentNullException>(() =>
            {
                new Characteristic(null!);
            });
            Assert.Equal("characteristic", exception.ParamName);
        }

        [Fact]
        public void CreateNewCharacteristic_IsReceivingPropertyIsFalse()
        {
            // Arrange & Act
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);

            Assert.False(characteristic.IsReceiving);
        }

        [Fact]
        public async Task ReadAsync_CannotRead_ThrowsInvalidOperationException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await characteristic.ReadAsync(TestContext.Current.CancellationToken);
            });

            Assert.Equal("The characteristic is not Read.", exception.Message);
        }

        [Fact]
        public async Task ReadAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            // Arrange
            var characteristic = new CharacteristicStub(CharacteristicPropertyFlags.Read);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await characteristic.ReadAsync(cts.Token);
            });
        }

        [Fact]
        public async Task ReadAsync_NativeOperationFails_ThrowsDeviceExceptionWithInnerException()
        {
            var nativeException = new InvalidOperationException("Native BLE failure.");
            var characteristic = new Characteristic(
                new FakeNativeCharacteristic(
                    CharacteristicPropertyType.Read,
                    CharacteristicWriteType.WithResponse,
                    nativeException));

            var exception = await Assert.ThrowsAsync<DeviceException>(
                () => characteristic.ReadAsync(TestContext.Current.CancellationToken));

            Assert.Same(nativeException, exception.InnerException);
        }

        [Fact]
        public async Task WriteAsync_CannotWrite_ThrowsInvalidOperationException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read | CharacteristicPropertyFlags.Notify);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await characteristic.WriteAsync("test", TestContext.Current.CancellationToken);
            });

            Assert.Equal("The characteristic is neither Write nor WriteWithoutResponse.", exception.Message);
        }

        [Fact]
        public async Task WriteAsync_TextIsNull_ThrowsArgumentNullException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Write);

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
                await characteristic.WriteAsync(null!, TestContext.Current.CancellationToken);
            });
        }

        [Theory]
        [InlineData(CharacteristicPropertyFlags.Write, CharacteristicWriteType.WithResponse)]
        [InlineData(CharacteristicPropertyFlags.WriteWithoutResponse, CharacteristicWriteType.WithoutResponse)]
        [InlineData(CharacteristicPropertyFlags.Write | CharacteristicPropertyFlags.WriteWithoutResponse, CharacteristicWriteType.WithResponse)]
        public async Task WriteAsync_SupportedProperties_SetsAndRestoresWriteType(
            CharacteristicPropertyFlags properties,
            CharacteristicWriteType expectedWriteType)
        {
            await AssertWriteTypeIsSetAndRestoredAsync(
                properties,
                expectedWriteType,
                characteristic => characteristic.WriteAsync("test", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task WriteWithConfirmationAsync_SetsAndRestoresWriteType()
        {
            await AssertWriteTypeIsSetAndRestoredAsync(
                CharacteristicPropertyFlags.Write,
                CharacteristicWriteType.WithResponse,
                characteristic => characteristic.WriteWithConfirmationAsync(
                    "test", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task WriteWithoutConfirmationAsync_SetsAndRestoresWriteType()
        {
            await AssertWriteTypeIsSetAndRestoredAsync(
                CharacteristicPropertyFlags.WriteWithoutResponse,
                CharacteristicWriteType.WithoutResponse,
                characteristic => characteristic.WriteWithoutConfirmationAsync(
                    "test", TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task WriteWithConfirmationAsync_WithoutWriteProperty_ThrowsInvalidOperationException()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.WriteWithoutResponse);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await characteristic.WriteWithConfirmationAsync(
                    "test", TestContext.Current.CancellationToken);
            });

            Assert.Equal("The characteristic does not allow writing with response.", exception.Message);
        }

        [Fact]
        public async Task WriteWithoutConfirmationAsync_WithoutWriteWithoutResponseProperty_ThrowsInvalidOperationException()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Write);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await characteristic.WriteWithoutConfirmationAsync(
                    "test", TestContext.Current.CancellationToken);
            });

            Assert.Equal("The characteristic does not allow writing without response.", exception.Message);
        }

        [Fact]
        public async Task WriteAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            // Arrange
            var characteristic = new CharacteristicStub(CharacteristicPropertyFlags.Write);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await characteristic.ReadAsync(cts.Token);
            });
        }

        private static async Task AssertWriteTypeIsSetAndRestoredAsync(
            CharacteristicPropertyFlags properties,
            CharacteristicWriteType expectedWriteType,
            Func<Characteristic, Task> write)
        {
            var originalWriteType = expectedWriteType == CharacteristicWriteType.WithResponse
                ? CharacteristicWriteType.WithoutResponse
                : CharacteristicWriteType.WithResponse;
            var nativeCharacteristic = new FakeNativeCharacteristic(
                (CharacteristicPropertyType)properties,
                originalWriteType);
            var characteristic = new Characteristic(nativeCharacteristic);

            await write(characteristic);

            Assert.Equal(expectedWriteType, nativeCharacteristic.WriteTypeDuringWrite);
            Assert.Equal(originalWriteType, nativeCharacteristic.WriteType);
            Assert.Equal("test"u8.ToArray(), nativeCharacteristic.ValueWritten);
        }

        [Fact]
        public void AttachTokenAggregator_CannotUpdate_ThrowsInvalidOperationException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read | CharacteristicPropertyFlags.Write);

            // Act & Assert
            var exception = Assert.Throws<InvalidOperationException>(() =>
            {
                characteristic.AttachTokenAggregator(new TokenAggregator());
            });

            Assert.Equal("The characteristic is neither Notify nor Indicate.", exception.Message);
        }

        [Fact]
        public void AttachTokenAggregator_TokenAggregatorIsNull_ThrowsArgumentNullException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);

            // Act & Assert
            Assert.Throws<ArgumentNullException>(() =>
            {
                characteristic.AttachTokenAggregator(null!);
            });
        }

        [Fact]
        public void AttachTokenAggregator_WhenAlreadyAttached_ThrowsInvalidOperationException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            var aggregator1 = new TokenAggregator();
            var aggregator2 = new TokenAggregator();

            characteristic.AttachTokenAggregator(aggregator1);

            // Act & Assert
            var exception = Assert.Throws<InvalidOperationException>(() =>
            {
                characteristic.AttachTokenAggregator(aggregator2);
            });

            Assert.Equal("TokenAggregator is already attached. Call DetachTokenAggregator first.", exception.Message);
        }

        [Fact]
        public void DetachTokenAggregator_WhenAttached_SuccessfullyDetaches()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            var aggregator = new TokenAggregator();
            characteristic.AttachTokenAggregator(aggregator);
            Assert.NotNull(characteristic.TokenAggregator);

            // Act
            characteristic.DetachTokenAggregator();

            // Assert
            Assert.Null(characteristic.TokenAggregator);
        }

        [Fact]
        public void DetachTokenAggregator_WhenNotAttached_DoesNothing()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            Assert.Null(characteristic.TokenAggregator);

            // Act & Assert (No exceptions)
            characteristic.DetachTokenAggregator();
            Assert.Null(characteristic.TokenAggregator);
        }

        [Fact]
        public async Task StartReceivingAsync_CannotUpdate_ThrowsInvalidOperationException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await characteristic.StartReceivingAsync(TestContext.Current.CancellationToken);
            });

            Assert.Equal("The characteristic is neither Notify nor Indicate.", exception.Message);
        }

        [Fact]
        public async Task StartReceivingAsync_WhenNativeCharacteristicIsNull_ThrowsDeviceException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);

            // Act & Assert
            var exception = await Assert.ThrowsAsync<DeviceException>(async () =>
            {
                await characteristic.StartReceivingAsync(TestContext.Current.CancellationToken);
            });

            Assert.IsType<NullReferenceException>(exception.InnerException);
        }

        [Fact]
        public async Task StartReceivingAsync_ExternalCancellation_ThrowsOperationCanceledException()
        {
            // Arrange
            var characteristic = new CharacteristicStub(CharacteristicPropertyFlags.Notify);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            {
                await characteristic.StartReceivingAsync(cts.Token);
            });
        }

        [Fact]
        public void Properties_WithTestConstructor_ReturnsCorrectFlags()
        {
            // Arrange
            var expectedFlags = CharacteristicPropertyFlags.Read | CharacteristicPropertyFlags.Write | CharacteristicPropertyFlags.Notify;
            var characteristic = new Characteristic(expectedFlags);

            // Act & Assert
            Assert.Equal(expectedFlags, characteristic.Properties);
        }

        [Fact]
        public void CanRead_WhenPropertiesIncludeRead_ReturnsTrue()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);
            Assert.True(characteristic.CanRead);
        }

        [Fact]
        public void CanRead_WhenPropertiesDoNotIncludeRead_ReturnsFalse()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Write);
            Assert.False(characteristic.CanRead);
        }

        [Fact]
        public void CanWrite_WhenPropertiesIncludeWrite_ReturnsTrue()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Write);
            Assert.True(characteristic.CanWrite);
        }

        [Fact]
        public void CanWrite_WhenPropertiesIncludeWriteWithoutResponse_ReturnsTrue()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.WriteWithoutResponse);
            Assert.True(characteristic.CanWrite);
        }

        [Fact]
        public void CanWrite_WhenPropertiesDoNotIncludeWrite_ReturnsFalse()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);
            Assert.False(characteristic.CanWrite);
        }

        [Fact]
        public void CanUpdate_WhenPropertiesIncludeNotify_ReturnsTrue()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            Assert.True(characteristic.CanUpdate);
        }

        [Fact]
        public void CanUpdate_WhenPropertiesIncludeIndicate_ReturnsTrue()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Indicate);
            Assert.True(characteristic.CanUpdate);
        }

        [Fact]
        public void CanUpdate_WhenPropertiesDoNotIncludeNotifyOrIndicate_ReturnsFalse()
        {
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);
            Assert.False(characteristic.CanUpdate);
        }

        [Fact]
        public async Task ReadAsync_WhenDisposed_ThrowsObjectDisposedException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);
            characteristic.Dispose();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            {
                await characteristic.ReadAsync(TestContext.Current.CancellationToken);
            });
        }

        [Fact]
        public async Task WriteAsync_WhenDisposed_ThrowsObjectDisposedException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Write);
            characteristic.Dispose();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            {
                await characteristic.WriteAsync("test", TestContext.Current.CancellationToken);
            });

            Assert.Equal(typeof(Characteristic).FullName, exception.ObjectName);
        }

        [Fact]
        public void AttachTokenAggregator_WhenDisposed_ThrowsObjectDisposedException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            characteristic.Dispose();

            // Act & Assert
            var exception = Assert.Throws<ObjectDisposedException>(() =>
            {
                characteristic.AttachTokenAggregator(new TokenAggregator());
            });

            Assert.Equal(typeof(Characteristic).FullName, exception.ObjectName);
        }

        [Fact]
        public async Task StartReceivingAsync_WhenDisposed_ThrowsObjectDisposedException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);
            characteristic.Dispose();

            // Act & Assert
            var exception = await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            {
                await characteristic.StartReceivingAsync(TestContext.Current.CancellationToken);
            });

            Assert.Equal(typeof(Characteristic).FullName, exception.ObjectName);
        }

        [Fact]
        public void Dispose_WhenCalledMultipleTimes_DoesNotThrowException()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);

            // Act
            characteristic.Dispose();

            // Assert (repeated Dispose must not throw an exception)
            var exception = Record.Exception(characteristic.Dispose);
            Assert.Null(exception);
        }

        [Fact]
        public void Properties_AfterDispose_StillAccessible()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read | CharacteristicPropertyFlags.Write);
            characteristic.Dispose();

            // Act & Assert - properties must be accessible even after Dispose
            Assert.Equal(CharacteristicPropertyFlags.Read | CharacteristicPropertyFlags.Write, characteristic.Properties);
            Assert.True(characteristic.CanRead);
            Assert.True(characteristic.CanWrite);
        }

        [Fact]
        public void Id_AfterDispose_StillAccessible()
        {
            // Arrange
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Read);
            characteristic.Dispose();

            // Act & Assert - Id must be accessible even after Dispose
            var exception = Record.Exception(() => _ = characteristic.Id);
            Assert.Null(exception);
        }

        [Fact]
        public void TokenAggregator_Initially_IsNull()
        {
            // Arrange & Act
            var characteristic = new Characteristic(CharacteristicPropertyFlags.Notify);

            // Assert
            Assert.Null(characteristic.TokenAggregator);
        }
    }
}
