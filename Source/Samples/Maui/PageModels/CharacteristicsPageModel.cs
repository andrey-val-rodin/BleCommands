using BleCommands.Core.Exceptions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MauiSample.Models;
using System.Collections.ObjectModel;

namespace MauiSample.PageModels
{
    public partial class CharacteristicsPageModel(DeviceHolder deviceHolder) : ObservableObject
    {
        public event Func<MyCharacteristic, Task<string>>? RequestUserInput;

        public DeviceHolder DeviceHolder { get; set; } = deviceHolder;

        [ObservableProperty]
        public partial bool IsBusy { get; set; }

        public ObservableCollection<MyCharacteristic> Characteristics { get; private set; } = [];

        [ObservableProperty]
        public partial string Error { get; set; } = string.Empty;

        [ObservableProperty]
        public partial MyCharacteristic? Item { get; set; }

        [RelayCommand]
        private async Task GetCharacteristicsAsync()
        {
            IsBusy = true;
            try
            {
                var service = DeviceHolder.SelectedService;
                if (service == null)
                    return;

                var characteristics = await service.GetCharacteristicsAsync();
                DeviceHolder.SetCharacteristics(characteristics);
                foreach (var characteristic in DeviceHolder.Characteristics)
                {
                    await characteristic.InitializeAsync();
                    Characteristics.Add(characteristic);
                }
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

        [RelayCommand]
        private async Task WriteAsync(MyCharacteristic characteristic)
        {
            if (characteristic == null)
                return;

            Item = characteristic;

            var handler = RequestUserInput;
            if (handler != null)
            {
                var input = await handler.Invoke(characteristic);
                if (input != null)
                {
                    try
                    {
                        await characteristic.WriteAsync(input);
                    }
                    catch (DeviceException ex)
                    {
                        Error = ex.Message;
                    }
                }
            }
        }

        [RelayCommand]
        private async Task ReadAsync(MyCharacteristic characteristic)
        {
            if (characteristic == null)
                return;

            Item = characteristic;

            try
            {
                characteristic.ReadValue = await characteristic.ReadAsync();
            }
            catch (DeviceException ex)
            {
                Error = ex.Message;
            }
        }

        [RelayCommand]
        private void ToggleNotifying(MyCharacteristic characteristic)
        {
            if (characteristic == null)
                return;

            Item = characteristic;
            characteristic.IsNotifying = !characteristic.IsNotifying;
        }
    }
}
