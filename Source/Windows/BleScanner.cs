using BleCommands.Core.Exceptions;
using BleCommands.Windows.Events;
using System.Collections.Concurrent;
using Windows.Devices.Bluetooth.Advertisement;

namespace BleCommands.Windows
{
    /// <summary>
    /// Bluetooth Low Energy scanner that searches for nearby BLE devices.
    /// </summary>
    public static class BleScanner
    {
        /// <summary>
        /// Default timeout for device search.
        /// </summary>
        public const int DefaultTimeoutSeconds = 5;
        /// <summary>
        /// Maximum timeout for device search.
        /// </summary>
        public const int MaxTimeoutSeconds = 60;

        /// <summary>
        /// Occurs when a new Bluetooth Low Energy device is discovered during scanning.
        /// </summary>
        /// <remarks>
        /// This event is raised for each unique device detected by the scanner. 
        /// The <see cref="DeviceDiscoveredEventArgs"/> contains the Bluetooth address of the device.
        /// </remarks>
        public static event EventHandler<DeviceDiscoveredEventArgs>? DeviceDiscovered;

        /// <summary>
        /// Scans for Bluetooth Low Energy devices.
        /// </summary>
        /// <param name="mode">The scanning mode. Defaults to <see cref="BluetoothLEScanningMode.Passive"/>,
        /// which is the system default and offers the best balance of performance and power consumption.
        /// Use <see cref="BluetoothLEScanningMode.Active"/> when you need to receive additional data
        /// from Scan Responses, such as when filtering by <see cref="BluetoothLEAdvertisement.LocalName"/>.
        /// </param>
        /// <param name="filter">Optional filter to narrow the range of devices to be scanned.</param>
        /// <param name="token">Cancellation token to stop the scanning operation.
        /// If not provided (default), the scan will run indefinitely.</param>
        /// <returns>A task that represents the asynchronous scanning operation.</returns>
        /// <remarks>
        /// <para>
        /// The scanning continues indefinitely until the cancellation token is triggered.
        /// Each time a new unique device is discovered, the <see cref="DeviceDiscovered"/> event is raised.
        /// </para>
        /// <para>
        /// <b>Important:</b> Without a cancellation token, the scan will never stop.
        /// </para>
        /// <para>
        /// <b>Filter behavior:</b> Some filters match data only available in Scan Responses.
        /// Use <b>Active</b> mode when filtering by such data (e.g., <see cref="BluetoothLEAdvertisement.LocalName"/>).
        /// </para>
        /// <para>
        /// <b>Usage examples:</b>
        /// <code>
        ///   // Scan with timeout (recommended)
        ///   using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        ///   try
        ///   {
        ///       await scanner.ScanAsync(token: cts.Token);
        ///   }
        ///   catch (OperationCanceledException)
        ///   {
        ///       // Expected upon cancellation request
        ///   }
        ///   
        ///   // Scan indefinitely (use with caution)
        ///   await scanner.ScanAsync();
        /// </code>
        /// </para>
        /// </remarks>
        /// <exception cref="OperationCanceledException">
        /// The operation was canceled via <paramref name="token"/>.
        /// </exception>
        /// <exception cref="DeviceException">
        /// Thrown if the Bluetooth scan fails.
        /// </exception>
        public static async Task ScanAsync(
            BluetoothLEScanningMode mode = BluetoothLEScanningMode.Passive,
            BluetoothLEAdvertisementFilter? filter = null,
            CancellationToken token = default)
        {
            var tcs = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            ConcurrentDictionary<ulong, byte> deviceRegistry = new();
            BluetoothLEAdvertisementWatcher? deviceWatcher = null;

            void Handler(object sender, BluetoothLEAdvertisementReceivedEventArgs args)
            {
                if (deviceRegistry.TryAdd(args.BluetoothAddress, 0))
                {
                    DeviceDiscovered?.Invoke(
                        null,
                        new DeviceDiscoveredEventArgs(args.BluetoothAddress));
                }
            }

            try
            {
                deviceWatcher = new BluetoothLEAdvertisementWatcher
                {
                    ScanningMode = mode
                };
                if (filter != null)
                    deviceWatcher.AdvertisementFilter = filter;

                deviceWatcher.Received += Handler;
                deviceWatcher.Start();

                using (token.Register(() => tcs.TrySetCanceled()))
                {
                    await tcs.Task.ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE scanning error.", ex);
            }
            finally
            {
                if (deviceWatcher != null)
                {
                    try
                    {
                        deviceWatcher.Received -= Handler;
                        deviceWatcher.Stop();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"BLE scan cleanup failed: {ex}");
                    }
                }
            }
        }

        /// <summary>
        /// Searches for a Bluetooth device by name with default timeout (5 seconds).
        /// </summary>
        /// <param name="deviceName">Name to search for.</param>
        /// <returns>Found device.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown if <paramref name="deviceName"/> is <c>null</c>, empty, or whitespace.
        /// </exception>
        /// <exception cref="TimeoutException">
        /// Device not found within <see cref="DefaultTimeoutSeconds"/>.
        /// </exception>
        /// <exception cref="DeviceException">Thrown on BLE scanning errors.</exception>
        public static async Task<Device> FindDeviceAsync(string deviceName)
        {
            return await FindDeviceAsync(deviceName,
                TimeSpan.FromSeconds(DefaultTimeoutSeconds)).ConfigureAwait(false);
        }

        /// <summary>
        /// Searches for a Bluetooth device by name with the specified timeout.
        /// </summary>
        /// <param name="deviceName">The name of the device to search for.</param>
        /// <param name="timeout">Maximum wait time for device discovery.</param>
        /// <returns>Found device.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown if <paramref name="deviceName"/> is <c>null</c>, empty, or whitespace.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown if the specified timeout is less than or equal to zero,
        /// or greater than 60 seconds.
        /// </exception>
        /// <exception cref="TimeoutException">
        /// Device not found within <paramref name="timeout"/>.
        /// </exception>
        /// <exception cref="DeviceException">Thrown on BLE scanning errors.</exception>
        public static async Task<Device> FindDeviceAsync(string deviceName, TimeSpan timeout)
        {
            return await FindDeviceAsync(deviceName, timeout, CancellationToken.None)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Searches for a Bluetooth device by name with the specified timeout.
        /// </summary>
        /// <param name="deviceName">The name of the device to search for.</param>
        /// <param name="timeout">Maximum wait time for device discovery.</param>
        /// <param name="token">Token that cancels the search before the timeout.</param>
        /// <returns>Found device.</returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown if <paramref name="deviceName"/> is <c>null</c>, empty, or whitespace.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Thrown if the specified timeout is less than or equal to zero,
        /// or greater than 60 seconds.
        /// </exception>
        /// <exception cref="OperationCanceledException">
        /// Thrown if the search is canceled by <paramref name="token"/>.
        /// </exception>
        /// <exception cref="TimeoutException">
        /// Device not found within <paramref name="timeout"/>.
        /// </exception>
        /// <exception cref="DeviceException">Thrown on BLE scanning errors.</exception>
        public static async Task<Device> FindDeviceAsync(
            string deviceName,
            TimeSpan timeout,
            CancellationToken token)
        {
            ValidateDeviceName(deviceName);
            ValidateTimeout(timeout);

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                timeoutCts.Token, token);
            try
            {
                return await FindDeviceInternalAsync(deviceName, linkedCts.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();

                throw new TimeoutException(
                    $"Device '{deviceName}' not found within {timeout.TotalMilliseconds} ms.");
            }
        }

        private static async Task<Device> FindDeviceInternalAsync(
            string deviceName,
            CancellationToken token)
        {
            try
            {
                var tcs = new TaskCompletionSource<Device>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                var deviceWatcher = new BluetoothLEAdvertisementWatcher
                {
                    ScanningMode = BluetoothLEScanningMode.Active,
                    AdvertisementFilter = new BluetoothLEAdvertisementFilter
                    {
                        Advertisement = new BluetoothLEAdvertisement
                        {
                            LocalName = deviceName
                        }
                    }
                };

                void Handler(object sender, BluetoothLEAdvertisementReceivedEventArgs args)
                {
                    if (args.Advertisement.LocalName == deviceName && !tcs.Task.IsCompleted)
                        tcs.TrySetResult(new Device(args.BluetoothAddress));
                }

                try
                {
                    deviceWatcher.Received += Handler;
                    deviceWatcher.Start();

                    await Task.WhenAny(
                        tcs.Task,
                        Task.Delay(Timeout.InfiniteTimeSpan, token)).ConfigureAwait(false);

                    return tcs.Task.IsCompleted
                        ? await tcs.Task.ConfigureAwait(false)
                        : throw new OperationCanceledException(token);
                }
                finally
                {
                    deviceWatcher.Received -= Handler;
                    deviceWatcher.Stop();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE scanning error.", ex);
            }
        }

        private static void ValidateDeviceName(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
                throw new ArgumentNullException(nameof(deviceName));
        }

        private static void ValidateTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(timeout),
                    "Timeout is less than or equal to zero.");

            if (timeout > TimeSpan.FromSeconds(MaxTimeoutSeconds))
                throw new ArgumentOutOfRangeException(nameof(timeout),
                    $"Timeout too long. Maximum is {MaxTimeoutSeconds} seconds.");
        }
    }
}
