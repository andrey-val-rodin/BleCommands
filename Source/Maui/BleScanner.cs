using BleCommands.Core.Contracts;
using BleCommands.Core.Exceptions;
using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;
using IAdapter = Plugin.BLE.Abstractions.Contracts.IAdapter;

namespace BleCommands.Maui
{
    /// <summary>
    /// Bluetooth Low Energy scanner.
    /// </summary>
    public class BleScanner : IBleScanner<Device>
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
        /// Gets reference to <see cref="IAdapter"/>.
        /// </summary>
        public static IAdapter Adapter => Plugin.BLE.CrossBluetoothLE.Current.Adapter;

        /// <summary>
        /// Occurs when a new Bluetooth Low Energy device is discovered during scanning.
        /// </summary>
        /// <remarks>
        /// This event is raised for each unique device detected by the scanner. 
        /// The <see cref="DeviceEventArgs"/> contains the native device.
        /// </remarks>
        public event EventHandler<DeviceEventArgs>? DeviceDiscovered
        {
            add { Adapter.DeviceDiscovered += value; }
            remove { Adapter.DeviceDiscovered -= value; }
        }

        /// <summary>
        /// Scans for Bluetooth Low Energy devices.
        /// </summary>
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
        /// <b>Configuration:</b>
        /// Before calling this method, you can configure the scan behavior by setting properties
        /// on <see cref="Adapter"/>:
        /// <list type="bullet">
        ///   <item>
        ///     <description>
        ///       <see cref="IAdapter.ScanMode"/> — Controls the scan mode (LowPower, Balanced, LowLatency).
        ///       Default is <see cref="ScanMode.LowLatency"/>.
        ///     </description>
        ///   </item>
        ///   <item>
        ///     <description>
        ///       <see cref="IAdapter.ScanMatchMode"/> — (Android only) Controls how advertisements are matched.
        ///     </description>
        ///   </item>
        /// </list>
        /// </para>
        /// <para>
        /// <b>Usage examples:</b>
        /// <code>
        ///   // Configure scan mode (optional)
        ///   BleScanner.Adapter.ScanMode = ScanMode.LowLatency;
        /// 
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
        public async Task ScanAsync(
            ScanFilterOptions? filter = null,
            CancellationToken token = default)
        {
            try
            {
                await Adapter.StartScanningForDevicesAsync(
                    scanFilterOptions: filter,
                    cancellationToken: token).ConfigureAwait(false);

                // Plugin.BLE's StartScanningForDevicesAsync does not throw
                // OperationCanceledException upon external cancellation, violating
                // the .NET cancellation contract.
                // This call compensates for the underlying library's defect to ensure
                // the correct cancellation semantics.
                token.ThrowIfCancellationRequested();
            }
            finally
            {
                await Adapter.StopScanningForDevicesAsync().ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task<Device?> FindDeviceAsync(string deviceName)
        {
            return await FindDeviceAsync(deviceName,
                TimeSpan.FromSeconds(DefaultTimeoutSeconds)).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<Device?> FindDeviceAsync(string deviceName, TimeSpan timeout)
        {
            return await FindDeviceAsync(deviceName, timeout, CancellationToken.None)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<Device?> FindDeviceAsync(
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
                return await FindDeviceInternalAsync(deviceName, linkedCts).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (
                timeoutCts.IsCancellationRequested && !token.IsCancellationRequested)
            {
                return null;
            }
        }

        private async Task<Device?> FindDeviceInternalAsync(
            string deviceName,
            CancellationTokenSource tokenSource)
        {
            try
            {
                var tcs = new TaskCompletionSource<Device?>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                void Handler(object? sender, DeviceEventArgs args)
                {
                    if (args.Device?.Name == deviceName)
                    {
                        if (tcs.TrySetResult(new Device(args.Device)))
                            tokenSource.Cancel();
                    }
                }

                Adapter.DeviceDiscovered += Handler;
                var scanMode = Adapter.ScanMode;
                Adapter.ScanMode = ScanMode.LowLatency;
                var scanTimeout = Adapter.ScanTimeout;
                Adapter.ScanTimeout = Timeout.Infinite;
                try
                {
                    using (tokenSource.Token.Register(() => tcs.TrySetCanceled()))
                    {
                        await Adapter.StartScanningForDevicesAsync(
                            scanFilterOptions: new ScanFilterOptions { DeviceNames = new[] { deviceName } },
                            cancellationToken: tokenSource.Token
                        ).ConfigureAwait(false);

                        return await tcs.Task.ConfigureAwait(false);
                    }
                }
                finally
                {
                    Adapter.DeviceDiscovered -= Handler;
                    Adapter.ScanTimeout = scanTimeout;
                    Adapter.ScanMode = scanMode;
                    await Adapter.StopScanningForDevicesAsync().ConfigureAwait(false);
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
