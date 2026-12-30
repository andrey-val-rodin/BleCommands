using BleCommands.Core.Exceptions;
using BleCommands.Maui;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MauiSample.Models;

namespace MauiSample.PageModels
{
    public partial class MainPageModel(DeviceHolder deviceHolder) : ObservableObject
    {
        public DeviceHolder DeviceHolder { get; set; } = deviceHolder;

        [ObservableProperty]
        public partial bool IsBusy { get; set; }

        [ObservableProperty]
        public partial bool IsPermissionsGranted { get; set; }

        [ObservableProperty]
        public partial string DeviceName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string Error { get; set; } = string.Empty;

        partial void OnDeviceNameChanged(string value)
        {
            Error = string.Empty;
        }

        [RelayCommand]
        private async Task ConnectAsync()
        {
            Error = string.Empty;
            IsBusy = true;
            try
            {
                var device = await BleScanner.FindDeviceAsync(DeviceName);
                if (device == null)
                {
                    Error = $"Failed to connect to '{DeviceName}'";
                    return;
                }

                await device.ConnectAsync();
                DeviceHolder.Device = device;

                await Shell.Current.GoToAsync("services", true);
            }
            catch (DeviceException ex)
            {
                Error = ex.Message;
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}