using BleCommands.Core;
using BleCommands.Core.Exceptions;

namespace BleCommands.Windows
{
    /// <summary>
    /// A client for working together with the accompanying BLECommands.Arduino library.
    /// </summary>
    public static class ArduinoClient
    {
        /// <summary>
        /// The service UUID.
        /// </summary>
        public static readonly Guid ServiceUuid = new("DB341FB3-8977-4C2D-AC6C-74540BD8B901");
        /// <summary>
        /// The command characteristic UUID.
        /// </summary>
        public static readonly Guid CommandCharacteristicUuid = new("DB341FB3-8977-4C2D-AC6C-74540BD8B902");
        /// <summary>
        /// The response characteristic UUID.
        /// </summary>
        public static readonly Guid ResponseCharacteristicUuid = new("DB341FB3-8977-4C2D-AC6C-74540BD8B903");
        /// <summary>
        /// The listening characteristic UUID.
        /// </summary>
        public static readonly Guid ListeningCharacteristicUuid = new("DB341FB3-8977-4C2D-AC6C-74540BD8B904");

        /// <summary>
        /// Creates BleTransport object.
        /// </summary>
        /// <param name="deviceName">A device name.</param>
        /// <param name="token">Cancellation token to cancel the operation.</param>
        /// <returns>A BleTransport object.</returns>
        /// <exception cref="OperationCanceledException">
        /// The operation was canceled via <paramref name="token"/>.
        /// </exception>
        /// <exception cref="DeviceException">
        /// Thrown if any errors occur.
        /// </exception>
        /// <remarks>
        /// Be sure to call the Dispose method or use the using statement on the transport object
        /// to release all system resources after use.
        /// </remarks>
        public static async Task<BleTransport> CreateTransportAsync(
            string deviceName, CancellationToken token = default)
        {
            return await CreateTransportAsync(
                deviceName, TokenAggregator.DefaultTokenDelimiter, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Creates BleTransport object.
        /// </summary>
        /// <param name="deviceName">A device name.</param>
        /// <param name="tokenDelimiter">The character that marks the end of a token.</param>
        /// <param name="token">Cancellation token to cancel the operation.</param>
        /// <returns>A BleTransport object.</returns>
        /// <exception cref="OperationCanceledException">
        /// The operation was canceled via <paramref name="token"/>.
        /// </exception>
        /// <exception cref="DeviceException">
        /// Thrown if any errors occur.
        /// </exception>
        /// <remarks>
        /// Be sure to call the Dispose method or use the using statement on the transport object
        /// to release all system resources after use.
        /// </remarks>
        public static async Task<BleTransport> CreateTransportAsync(
            string deviceName,
            char tokenDelimiter,
            CancellationToken token = default)
        {
            if (!await BluetoothHelper.IsBluetoothAvailableAsync(token).ConfigureAwait(false))
                throw new DeviceException("Bluetooth is not available.");
            if (!await BluetoothHelper.IsBluetoothOnAsync(token).ConfigureAwait(false))
                throw new DeviceException("Bluetooth is not turned on.");

            var device = await CreateDeviceAsync(deviceName, token).ConfigureAwait(false);
            try
            {
                var service = await device.GetServiceAsync(ServiceUuid, token).ConfigureAwait(false);
                if (service == null)
                {
                    device.Dispose();
                    throw new DeviceException($"Service '{ServiceUuid}' not found.");
                }

                var commandCharacteristic = await service.GetCharacteristicAsync(
                    CommandCharacteristicUuid, token).ConfigureAwait(false);
                if (commandCharacteristic == null)
                {
                    device.Dispose();
                    throw new DeviceException($"Command characteristic '{CommandCharacteristicUuid}' not found.");
                }

                var responseCharacteristic = await service.GetCharacteristicAsync(
                    ResponseCharacteristicUuid, token).ConfigureAwait(false);
                if (responseCharacteristic == null)
                {
                    device.Dispose();
                    throw new DeviceException($"Response characteristic '{ResponseCharacteristicUuid}' not found.");
                }

                var listeningCharacteristic = await service.GetCharacteristicAsync(
                    ListeningCharacteristicUuid, token).ConfigureAwait(false);
                if (listeningCharacteristic == null)
                {
                    device.Dispose();
                    throw new DeviceException($"Listening characteristic '{ListeningCharacteristicUuid}' not found.");
                }

                return new BleTransport(
                    device,
                    service,
                    commandCharacteristic,
                    responseCharacteristic,
                    listeningCharacteristic,
                    tokenDelimiter);
            }
            catch
            {
                device.Dispose();
                throw;
            }
        }

        private static async Task<Device> CreateDeviceAsync(string deviceName, CancellationToken token)
        {
            Device device;
            try
            {
                var timeout = TimeSpan.FromSeconds(BleScanner.DefaultTimeoutSeconds);
                device = await BleScanner.FindDeviceAsync(
                    deviceName, timeout, token).ConfigureAwait(false);
            }
            catch (TimeoutException e)
            {
                throw new DeviceException($"Device '{deviceName}' bot found.", e);
            }

            await device.ConnectAsync(token).ConfigureAwait(false);
            return device;
        }
    }
}
