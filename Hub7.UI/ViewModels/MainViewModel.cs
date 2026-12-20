using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    /// <summary>Модель представления главного окна Hub7.</summary>
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        private readonly Hub7Config config;
        private readonly IProcessService processService;
        private readonly IconService iconService;
        private readonly DispatcherTimer refreshTimer;

        /// <summary>Создаёт модель главного окна.</summary>
        public MainViewModel(
            Hub7Config config,
            IProcessService processService,
            IconService iconService)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.iconService = iconService ?? throw new ArgumentNullException("iconService");

            Tiles = new ObservableCollection<AppTileViewModel>();
            RefreshCommand = new RelayCommand(_ => Refresh());

            foreach (AppEntry app in this.config.Apps)
            {
                Tiles.Add(new AppTileViewModel(app, this.processService, this.iconService));
            }

            refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            refreshTimer.Tick += OnRefreshTick;
        }

        /// <summary>Плитки приложений.</summary>
        public ObservableCollection<AppTileViewModel> Tiles { get; private set; }

        /// <summary>Команда принудительного обновления.</summary>
        public ICommand RefreshCommand { get; private set; }

        /// <summary>Запускает периодическое обновление.</summary>
        public void Start()
        {
            refreshTimer.Start();
        }

        /// <summary>Останавливает периодическое обновление.</summary>
        public void Stop()
        {
            refreshTimer.Stop();
        }

        /// <summary>Останавливает таймер и освобождает его подписку.</summary>
        public void Dispose()
        {
            refreshTimer.Stop();
            refreshTimer.Tick -= OnRefreshTick;
        }

        /// <summary>Обновляет все плитки.</summary>
        public void Refresh()
        {
            foreach (AppTileViewModel tile in Tiles)
            {
                tile.Refresh();
            }
        }

        private void OnRefreshTick(object sender, EventArgs e)
        {
            Refresh();
        }
    }
}
