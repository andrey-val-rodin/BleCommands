using BleCommands.Core;
using BleCommands.Core.Contracts;
using BleCommands.Core.Enums;
using BleCommands.Core.Events;
using BleCommands.Core.Exceptions;
using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.EventArgs;
using System.Text;
using NativeCharacteristic = Plugin.BLE.Abstractions.Contracts.ICharacteristic;

namespace BleCommands.Maui
{
    /// <summary>
    /// MAUI implementation of <see cref="ICharacteristic{TNativeCharacteristic}"/>
    /// using the Plugin.BLE abstraction layer.
    /// </summary>
    public class Characteristic : ICharacteristic<NativeCharacteristic>
    {
        private readonly Lock _lock = new();
        private bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="Characteristic"/> class
        /// using a native <see cref="Plugin.BLE.Abstractions.Contracts.ICharacteristic"/>.
        /// </summary>
        /// <param name="characteristic">
        /// The <see cref="Plugin.BLE.Abstractions.Contracts.ICharacteristic"/> to wrap.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="characteristic"/> is <c>null</c>.
        /// </exception>
        public Characteristic(NativeCharacteristic characteristic)
        {
            NativeCharacteristic = characteristic ??
                throw new ArgumentNullException(nameof(characteristic));
            Id = NativeCharacteristic.Id;
            Properties = (CharacteristicPropertyFlags)NativeCharacteristic.Properties;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Characteristic"/> class
        /// for testing purposes.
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
        public NativeCharacteristic NativeCharacteristic { get; }

        /// <inheritdoc/>
        public Guid Id { get; private set; }

        /// <inheritdoc/>
        public CharacteristicPropertyFlags Properties { get; private set; }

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
                await NativeCharacteristic.ReadAsync(token).ConfigureAwait(false);
                return ConvertToString(NativeCharacteristic.Value);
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

            await WriteAsync(text, CharacteristicWriteType.WithResponse, token).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task WriteWithoutConfirmationAsync(string text, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!Properties.HasFlag(CharacteristicPropertyFlags.WriteWithoutResponse))
                throw new InvalidOperationException(
                    $"The characteristic does not allow writing without response.");

            await WriteAsync(text, CharacteristicWriteType.WithoutResponse, token).ConfigureAwait(false);
        }

        private async Task WriteAsync(string text, CharacteristicWriteType writeType,
            CancellationToken token = default)
        {
            try
            {
                var oldWriteType = NativeCharacteristic.WriteType;
                NativeCharacteristic.WriteType = writeType;
                try
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    await NativeCharacteristic.WriteAsync(bytes, token).ConfigureAwait(false);
                }
                finally
                {
                    NativeCharacteristic.WriteType = oldWriteType;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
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
            if (!CanUpdate)
                throw new InvalidOperationException("The characteristic is neither Notify nor Indicate.");

            try
            {
                await NativeCharacteristic.StartUpdatesAsync(token).ConfigureAwait(false);
                NativeCharacteristic.ValueUpdated += NativeCharacteristic_ValueUpdated;
                IsReceiving = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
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
                await NativeCharacteristic.StopUpdatesAsync(token).ConfigureAwait(false);
                NativeCharacteristic.ValueUpdated -= NativeCharacteristic_ValueUpdated;
                IsReceiving = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE characteristic receive stop error.", ex);
            }
        }

        /// <summary>
        /// Handles the ValueUpdated event from the native characteristic.
        /// </summary>
        /// <remarks>
        /// This method converts the received bytes to a UTF-8 string, raises the
        /// <see cref="ValueReceived"/> event, and appends the string to the attached
        /// token aggregator if one exists.
        /// </remarks>
        private void NativeCharacteristic_ValueUpdated(object? sender, CharacteristicUpdatedEventArgs e)
        {
            var bytes = e.Characteristic.Value;
            ValueReceived?.Invoke(this, new ByteArrayEventArgs(bytes));

            TokenAggregator? tokenAggregator;
            lock (_lock)
            {
                tokenAggregator = TokenAggregator;
            }

            tokenAggregator?.Append(e.Characteristic.StringValue);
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
                    NativeCharacteristic.ValueUpdated -= NativeCharacteristic_ValueUpdated;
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
