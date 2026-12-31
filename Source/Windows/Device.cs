using BleCommands.Core.Contracts;
using BleCommands.Core.Exceptions;
using BleCommands.Windows.Extensions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace BleCommands.Windows
{
    /// <summary>
    /// Windows implementation of <see cref="IDevice{TNativeDevice, TService}"/>
    /// using the Windows.Devices.Bluetooth abstraction layer.
    /// </summary>
    public class Device : IDevice<BluetoothLEDevice, Service>
    {
        private readonly ulong _bluetoothAddress;
        private GattSession? _gattSession;
        private readonly List<IDisposable> _children = [];
        private bool _disposed = false;

        /// <inheritdoc/>
        public event EventHandler? Disconnected;

        /// <summary>
        /// Initializes a new instance of the <see cref="Device"/> class using a Bluetooth address.
        /// </summary>
        /// <param name="bluetoothAddress">The Bluetooth address of the device.</param>
        /// <remarks>
        /// The <see cref="ConnectAsync"/> method will fail
        /// if the device isn't paired and it isn't found in the system cache.
        /// The recommended way for obtaining a device is using <see cref="BleScanner"/>.
        /// </remarks>
        public Device(ulong bluetoothAddress)
        {
            _bluetoothAddress = bluetoothAddress;
        }

        /// <inheritdoc/>
        public string Id => NativeDevice?.DeviceId ?? string.Empty;

        /// <inheritdoc/>
        public string Name => NativeDevice?.Name ?? string.Empty;

        /// <inheritdoc/>
        public bool IsConnected => NativeDevice?.ConnectionStatus == BluetoothConnectionStatus.Connected;

        /// <summary>
        /// Gets the platform-specific device
        /// </summary>
        public BluetoothLEDevice? NativeDevice { get; protected set; }

        /// <summary>
        /// Initiates process of connection to the device.
        /// </summary>
        /// <param name="token">Cancellation token to cancel the operation.</param>
        /// <exception cref="ObjectDisposedException">
        /// Thrown if the device has been disposed.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// Thrown if the device has already been connected.
        /// </exception>
        /// <exception cref="OperationCanceledException">
        /// The operation was canceled via <paramref name="token"/>.
        /// </exception>
        /// <exception cref="DeviceException">
        /// Thrown if connecting to the Bluetooth device fails.
        /// </exception>
        /// <remarks>
        /// <para>
        /// This method is intended to be called once per instance lifecycle.
        /// The connection will be established shortly.
        /// </para>
        /// <para>
        /// The underlying Windows BLE API may not support cancellation.
        /// </para>
        /// <para>
        /// If the connection attempt fails, or if the connection is later lost
        /// (see <see cref="Disconnected"/>), the device should be disposed and
        /// a new instance should be created instead of attempting to reconnect
        /// with the same object.
        /// </para>
        /// </remarks>
        public async Task ConnectAsync(CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (NativeDevice != null)
                throw new InvalidOperationException("Device has already been connected.");

            BluetoothLEDevice? nativeDevice = null;
            GattSession? gattSession = null;
            try
            {
                nativeDevice = await BluetoothLEDevice
                    .FromBluetoothAddressAsync(_bluetoothAddress)
                    .AsTask(token)
                    .ConfigureAwait(false) ??
                    throw new DeviceException("Unable to find the device identified by bluetooth address " +
                        $"{_bluetoothAddress}. This occurs especially often if the device is not paired " +
                        $"and is not found in the system cache.");

                // Create and configure GATT session to maintain connection
                gattSession = await GattSession.FromDeviceIdAsync(nativeDevice.BluetoothDeviceId)
                    .AsTask(token)
                    .ConfigureAwait(false);
                gattSession.MaintainConnection = true;

                // Monitor connection status
                nativeDevice.ConnectionStatusChanged += NativeDevice_ConnectionStatusChanged;

                NativeDevice = nativeDevice;
                _gattSession = gattSession;
            }
            catch (Exception ex)
            {
                gattSession?.Dispose();
                nativeDevice?.Dispose();
                if (ex is OperationCanceledException or DeviceException)
                    throw;

                throw new DeviceException("BLE device connection error.", ex);
            }
        }

        private void NativeDevice_ConnectionStatusChanged(BluetoothLEDevice sender, object args)
        {
            if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
                Disconnected?.Invoke(this, EventArgs.Empty);
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<Service>> GetServicesAsync(CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (NativeDevice == null)
                throw new InvalidOperationException("Device is not connected.");

            GattDeviceServicesResult gattResult;
            try
            {
                gattResult = await NativeDevice.GetGattServicesAsync(BluetoothCacheMode.Cached)
                    .AsTask(token)
                    .ConfigureAwait(false);
                gattResult.ThrowIfError();
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException && ex is not DeviceException)
            {
                throw new DeviceException("BLE device services retrieval error.", ex);
            }

            var nativeServices = gattResult.Services;

            var result = nativeServices == null
                ? []
                : nativeServices.Select(s => new Service(s)).ToList();

            foreach (var service in result)
            {
                ((IChildDisposer)this).RegisterChild(service);
            }

            return result;
        }

        /// <inheritdoc/>
        public async Task<Service?> GetServiceAsync(Guid id, CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (NativeDevice == null)
                throw new InvalidOperationException("Device is not connected.");

            GattDeviceServicesResult gattResult;
            try
            {
                gattResult = await NativeDevice.GetGattServicesForUuidAsync(id, BluetoothCacheMode.Cached)
                    .AsTask(token)
                    .ConfigureAwait(false);
                gattResult.ThrowIfError();
            }
            catch (Exception ex) when (
                ex is not OperationCanceledException && ex is not DeviceException)
            {
                throw new DeviceException("BLE device service retrieval error.", ex);
            }

            var nativeService = gattResult.Services?.Count > 0 ? gattResult.Services[0] : null;
            if (nativeService == null)
                return null;

            var result = new Service(nativeService);
            ((IChildDisposer)this).RegisterChild(result);

            return result;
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
                if (disposing)
                {
                    if (NativeDevice != null)
                    {
                        NativeDevice.ConnectionStatusChanged -= NativeDevice_ConnectionStatusChanged;
                        NativeDevice.Dispose();
                        NativeDevice = null;

                        foreach (var child in _children)
                        {
                            child.Dispose();
                        }
                    }

                    _gattSession?.Dispose();
                }

                _disposed = true;
            }
        }

        /// <summary>
        /// Explicit interface implementation. Registers a child element for future disposing.
        /// </summary>
        /// <param name="child">A child.</param>
        /// <exception cref="ObjectDisposedException">Thrown if the device has been disposed.</exception>
        /// <exception cref="ArgumentNullException">Thrown if any characteristic is null.</exception>
        void IChildDisposer.RegisterChild(IDisposable child)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(child);

            _children.Add(child);
        }

        /// <summary>
        /// Releases the unmanaged resources used by the device.
        /// Be sure to call Dispose or use a using statement to free all system resources of the BLE device.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
