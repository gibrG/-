using System;
using System.Windows.Input;
using Hub7.Core.Models;

namespace Hub7.UI.ViewModels
{
    /// <summary>Модель плитки режима.</summary>
    public sealed class ModeViewModel : ObservableObject
    {
        private bool isActive;
        private readonly Action<ModeViewModel> execute;

        public ModeViewModel(Mode mode, Action<ModeViewModel> execute)
        {
            if (mode == null)
            {
                throw new ArgumentNullException("mode");
            }

            this.execute = execute ?? throw new ArgumentNullException("execute");
            Id = mode.Id;
            Name = mode.Name;
            Hotkey = mode.Hotkey;
            ExecuteCommand = new RelayCommand(_ => this.execute(this));
        }

        public string Id { get; private set; }

        public string Name { get; private set; }

        public string Hotkey { get; private set; }

        public bool IsActive
        {
            get { return isActive; }
            set { SetProperty(ref isActive, value); }
        }

        public ICommand ExecuteCommand { get; private set; }
    }
}
