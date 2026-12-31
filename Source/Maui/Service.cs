using BleCommands.Core.Contracts;
using BleCommands.Core.Exceptions;
using NativeCharacteristic = Plugin.BLE.Abstractions.Contracts.ICharacteristic;
using NativeService = Plugin.BLE.Abstractions.Contracts.IService;

namespace BleCommands.Maui
{
    /// <summary>
    /// MAUI implementation of <see cref="IService{TService,TCharacteristic}"/>
    /// using the Plugin.BLE abstraction layer.
    /// </summary>
    public class Service : IService<NativeService, Characteristic>
    {
        private readonly List<IDisposable> _children = [];
        private bool _disposed = false;

        /// <summary>
        /// Initializes a new instance of the <see cref="Service"/> class.
        /// </summary>
        /// <param name="nativeService">
        /// The native <see cref="Plugin.BLE.Abstractions.Contracts.IService"/> instance.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="nativeService"/> is <c>null</c>.
        /// </exception>
        public Service(NativeService nativeService)
        {
            NativeService = nativeService ?? throw new ArgumentNullException(nameof(nativeService));
            Id = NativeService.Id;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Service"/> class for testing purposes.
        /// </summary>
        /// <remarks>
        /// This constructor is intended for unit testing only. It creates a service
        /// without requiring an actual Bluetooth connection.
        /// </remarks>
        internal Service()
        {
            NativeService = null!;
            Id = Guid.Empty;
        }

        /// <inheritdoc/>
        public Guid Id { get; private set; }

        /// <inheritdoc/>
        public NativeService NativeService { get; }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<Characteristic>> GetCharacteristicsAsync(
            CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            IReadOnlyList<NativeCharacteristic>? nativeCharacteristics;
            try
            {
                nativeCharacteristics = await NativeService.GetCharacteristicsAsync(token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE service characteristics retrieval error.", ex);
            }

            var result = nativeCharacteristics == null
                ? []
                : nativeCharacteristics.Select(static c => new Characteristic(c)).ToList();

            foreach (var characteristic in result)
            {
                ((IChildDisposer)this).RegisterChild(characteristic);
            }

            return result;
        }

        /// <inheritdoc/>
        public async Task<Characteristic?> GetCharacteristicAsync(
            Guid id, CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            NativeCharacteristic? nativeCharacteristic;
            try
            {
                nativeCharacteristic = await NativeService.GetCharacteristicAsync(id, token)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new DeviceException("BLE service characteristic retrieval error.", ex);
            }

            if (nativeCharacteristic == null)
                return null;

            var result = new Characteristic(nativeCharacteristic);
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
                    NativeService?.Dispose();

                    foreach (var child in _children)
                    {
                        child.Dispose();
                    }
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

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}
