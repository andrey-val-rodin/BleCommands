# Changelog

## 4.0.0
**Breaking changes:**
- Remove the IBleScanner interface. Both the MAUI implementation and the Windows implementation contain a public ScanAsync method, but their signatures differ. The existence of this interface serves no real purpose
- BleScanner classes made static
- Maui.BleScanner throws InvalidOperationException with the message "Scan already in progress" if a scan is initiated while one is already underway
- FindDeviceAsync methods throw TimeoutException if device is not found
- SendCommandAsync methods throw TimeoutException if no response is received
- ArduinoClient.CreateTransportAsync methods throw DeviceException if any errors occur
## 3.7.0
- Upgrade NuGet packages
- BleCommands.Maui uses the latest version of the Plugin.BLE library
- BleCommands.Maui 3.7.0 requires .NET 10; users who need to use .NET 9 should remain on BleCommands.Maui 3.6.0. Other packages (Core, Windows) continue to support .NET 9
- Proper operation of BleTransport when a Command Characteristic has only "Write" property
- OperationCancelledException in case of external cancellation of SendCommandAsync
## 3.6.0
- New methods WriteWithConfirmationAsync and WriteWithoutConfirmationAsync
## 3.5.3
- Optimization of TokenAggregator.Append
## 3.5.2
- Add .NET 10.0 target framework to BleCommands.Windows
- InvalidOperationException in BleTransport.StartAsync if the transport is already started
- InvalidOperationException if the device is already connected and rollback if connection fails
- CancellationToken in IsBluetoothAvailableAsync and IsBluetoothOnAsync
- Remove redundant ThrowIfCancellationRequested calls
## 3.5.1
- ArduinoClient: Using CancellationToken in call to FindDeviceAsync
- Improve ConvertToString
- Update documentation
## 3.5.0
- **Added**: The BleTransport.StartAsync method is now virtual, allowing derived transport classes to modify its behavior
- **Changed**: The base transport implementation no longer specially handles a shared Response and Listening characteristics. Devices with a single characteristic require a specialized transport implementation
## 3.4.0
- Ability to cancel operation FindDeviceAsync
## 3.3.4
- Improvements in transport disposal
- Update documentation
## 3.3.3
- Validate timeout in StartListening
- Use option RunContinuationsAsynchronously in TaskCompletionSource
- Update documentation
## 3.3.2
- Validation of BleTransport.ResponseTimeout
- Throw OperationCanceledException in case of external cancellation request
## 3.3.1
- Add missing ConfigureAwait calls
## 3.3.0
- Add scanning capability
## 3.2.0
- Ability to override token delimiter
## 3.1.2
- Ability to exchange long texts in Android without specifying MTU size
## 3.1.1
- Remove redundant parent check in BleTransport
## 3.1.0
- Add ICharacteristic.StopReceivingAsync() method and ICharacteristic.IsReceiving property
## 3.0.0
- Breaking changes in BluetoothHelper class (MAUI and Windows)
- Reorganize XML documentation
## 2.0.2
- Exclude Microsoft.VisualStudio.Threading
## 2.0.1
- Deterministic build
## 2.0.0
- Remove unnecessary semaphores
- IBleScanner interface no longer inherits IDisposable
- Increase thread safety of Characteristics
## 1.1.0
- Add XML documentation and debugging symbols (snupkg)
## 1.0.6
- Update NuGet packages
## 1.0.5
- Ensure the correct order of incoming tokens
## 1.0.4
- Exclude terminator when sending command
- Change documentation
## 1.0.3
- Add XML comments
- Minor improvements
## 1.0.2
- Add documentation
- Change package tags
- Improvements and corrections
## 1.0.1
- Initial revision
