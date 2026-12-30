using BleCommands.Core;
using BleCommands.Core.Contracts;
using BleCommands.Core.Enums;
using BleCommands.Core.Events;
using BleCommands.Core.Exceptions;
using BleCommands.Windows.Extensions;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace BleCommands.Windows
{
    /// <summary>
    /// Windows implementation of <see cref="ICharacteristic{TNativeCharacteristic}"/>
    /// using the Windows.Devices.Bluetooth.GenericAttributeProfile abstraction layer.
    /// </summary>
    public class Characteristic : ICharacteristic<GattCharacteristic>
    {
        private readonly Lock _lock = new();
        private bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="Characteristic"/> class
        /// using a native <see cref="GattCharacteristic"/>.
        /// </summary>
        /// <param name="characteristic">The <see cref="GattCharacteristic"/> to wrap.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="characteristic"/> is <c>null</c>.
        /// </exception>
        public Characteristic(GattCharacteristic characteristic)
        {
            NativeCharacteristic = characteristic ??
                throw new ArgumentNullException(nameof(characteristic));
            Id = NativeCharacteristic.Uuid;
            Properties = (CharacteristicPropertyFlags)NativeCharacteristic.CharacteristicProperties;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Characteristic"/> class for testing purposes.
        /// </summary>
        /// <param name="properties">The characteristic properties to simulate.</param>
        /// <remarks>
        /// This constructor is intended for unit testing only. It creates a characteristic
        /// without requiring an actual Bluetooth connection.
        /// </remarks>
        internal Characteristic(CharacteristicPropertyFlags properties)
        {
            NativeCharacteristic = null!;
            Properties = properties;
        }

        /// <inheritdoc/>
        public event EventHandler<ByteArrayEventArgs>? ValueReceived;

        /// <inheritdoc/>
        public GattCharacteristic NativeCharacteristic { get; }

        /// <inheritdoc/>
        public Guid Id { get; private init; }

        /// <inheritdoc/>
        public CharacteristicPropertyFlags Properties { get; private init; }

        /// <inheritdoc/>
        public bool CanRead => Properties.HasFlag(CharacteristicPropertyFlags.Read);

        /// <inheritdoc/>
        public bool CanUpdate => Properties.HasFlag(CharacteristicPropertyFlags.Notify) ||
                                 Properties.HasFlag(CharacteristicPropertyFlags.Indicate);

        /// <inheritdoc/>
        public bool CanWrite => Properties.HasFlag(CharacteristicPropertyFlags.Write) ||
                                Properties.HasFlag(CharacteristicPropertyFlags.WriteWithoutResponse);

        /// <inheritdoc/>
        public bool IsReceiving { get; private set; }

        /// <inheritdoc/>
        public TokenAggregator? TokenAggregator { get; private set; }

        /// <inheritdoc/>
        public async Task<string> ReadAsync(CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!CanRead)
                throw new InvalidOperationException("The characteristic is not Read.");

            try
            {
                var result = await NativeCharacteristic
                    .ReadValueAsync()
                    .AsTask(token)
                    .ConfigureAwait(false);
                var bytes = result.GetValueOrThrowIfError();
                return ConvertToString(bytes);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE characteristic read error.", ex);
            }
        }

        /// <inheritdoc/>
        public async Task WriteAsync(string text, CancellationToken token = default)
        {
            if (!CanWrite)
                throw new InvalidOperationException(
                    "The characteristic is neither Write nor WriteWithoutResponse.");

            if (Properties.HasFlag(CharacteristicPropertyFlags.Write))
            {
                await WriteWithConfirmationAsync(text, token).ConfigureAwait(false);
            }
            else
            {
                await WriteWithoutConfirmationAsync(text, token).ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task WriteWithConfirmationAsync(string text, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!Properties.HasFlag(CharacteristicPropertyFlags.Write))
                throw new InvalidOperationException(
                    $"The characteristic does not allow writing with response.");

            await WriteAsync(text, GattWriteOption.WriteWithResponse, token).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task WriteWithoutConfirmationAsync(string text, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!Properties.HasFlag(CharacteristicPropertyFlags.WriteWithoutResponse))
                throw new InvalidOperationException(
                    $"The characteristic does not allow writing without response.");

            await WriteAsync(text, GattWriteOption.WriteWithoutResponse, token).ConfigureAwait(false);
        }

        private async Task WriteAsync(string text, GattWriteOption writeOption, CancellationToken token = default)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                IBuffer value = CryptographicBuffer.CreateFromByteArray(bytes);
                var result = await NativeCharacteristic
                    .WriteValueWithResultAsync(value, writeOption)
                    .AsTask(token)
                    .ConfigureAwait(false);
                result.ThrowIfError();
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException && ex is not DeviceException)
            {
                throw new DeviceException("BLE characteristic write error.", ex);
            }
        }

        /// <summary>
        /// Converts a byte array to a UTF-8 string.
        /// </summary>
        /// <param name="value">The byte array to convert.</param>
        /// <returns>
        /// The decoded string, with invalid UTF-8 sequences replaced by U+FFFD.
        /// Returns an empty string if <paramref name="value"/> is <c>null</c>.
        /// </returns>
        public static string ConvertToString(byte[] value)
        {
            return value == null ? string.Empty : Encoding.UTF8.GetString(value);
        }

        /// <inheritdoc/>
        public void AttachTokenAggregator(TokenAggregator tokenAggregator)
        {
            ArgumentNullException.ThrowIfNull(tokenAggregator);
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!CanUpdate)
                throw new InvalidOperationException("The characteristic is neither Notify nor Indicate.");

            lock (_lock)
            {
                if (TokenAggregator != null)
                    throw new InvalidOperationException(
                        "TokenAggregator is already attached. Call DetachTokenAggregator first.");

                TokenAggregator = tokenAggregator;
            }
        }

        /// <inheritdoc/>
        public void DetachTokenAggregator()
        {
            lock (_lock)
            {
                TokenAggregator = null;
            }
        }

        /// <inheritdoc/>
        public async Task StartReceivingAsync(CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsReceiving)
                throw new InvalidOperationException("Receiving is in progress already.");

            GattClientCharacteristicConfigurationDescriptorValue descriptor;
            if (Properties.HasFlag(CharacteristicPropertyFlags.Notify))
                descriptor = GattClientCharacteristicConfigurationDescriptorValue.Notify;
            else if (Properties.HasFlag(CharacteristicPropertyFlags.Indicate))
                descriptor = GattClientCharacteristicConfigurationDescriptorValue.Indicate;
            else
                throw new InvalidOperationException("The characteristic is neither Notify nor Indicate.");

            try
            {
                var result = await NativeCharacteristic
                    .WriteClientCharacteristicConfigurationDescriptorWithResultAsync(descriptor)
                    .AsTask(token)
                    .ConfigureAwait(false);
                result.ThrowIfError();

                NativeCharacteristic.ValueChanged += NativeCharacteristic_ValueChanged;
                IsReceiving = true;
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException && ex is not DeviceException)
            {
                throw new DeviceException("BLE characteristic receive start error.", ex);
            }
        }

        /// <inheritdoc/>
        public async Task StopReceivingAsync(CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!IsReceiving)
                throw new InvalidOperationException("Receiving is not in progress.");

            try
            {
                var result = await NativeCharacteristic.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None)
                    .AsTask(token)
                    .ConfigureAwait(false);
                result.ThrowIfError();

                NativeCharacteristic.ValueChanged -= NativeCharacteristic_ValueChanged;
                IsReceiving = false;
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException && ex is not DeviceException)
            {
                throw new DeviceException("BLE characteristic receive stop error.", ex);
            }
        }

        /// <summary>
        /// Handles the ValueChanged event from the native characteristic.
        /// </summary>
        /// <remarks>
        /// This method converts the received bytes to a UTF-8 string, raises the
        /// <see cref="ValueReceived"/> event, and appends the string to the attached
        /// token aggregator if one exists.
        /// </remarks>
        protected void NativeCharacteristic_ValueChanged(GattCharacteristic sender, GattValueChangedEventArgs e)
        {
            var bytes = e.CharacteristicValue.ToArray();
            ValueReceived?.Invoke(this, new ByteArrayEventArgs(bytes));

            TokenAggregator? tokenAggregator;
            lock (_lock)
            {
                tokenAggregator = TokenAggregator;
            }

            tokenAggregator?.Append(ConvertToString(bytes));
        }

        /// <summary>
        /// Releases managed and unmanaged resources.
        /// </summary>
        /// <param name="disposing">
        /// <c>true</c> to release both managed and unmanaged resources;
        /// <c>false</c> to release only unmanaged resources.
        /// </param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing && NativeCharacteristic != null)
                {
                    NativeCharacteristic.ValueChanged -= NativeCharacteristic_ValueChanged;
                }

                _disposed = true;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
