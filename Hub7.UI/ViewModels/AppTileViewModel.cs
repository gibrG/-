using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    /// <summary>Модель плитки приложения.</summary>
    public sealed class AppTileViewModel : ObservableObject
    {
        private readonly AppEntry app;
        private readonly IProcessService processService;
        private readonly IconService iconService;
        private bool isRunning;
        private string uptimeText;

        /// <summary>Создаёт плитку приложения.</summary>
        public AppTileViewModel(
            AppEntry app,
            IProcessService processService,
            IconService iconService)
        {
            this.app = app ?? throw new ArgumentNullException("app");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.iconService = iconService ?? throw new ArgumentNullException("iconService");

            Name = app.Name ?? "Без имени";
            Icon = ConvertIcon(iconService.GetIcon(app));
            StartCommand = new RelayCommand(_ => Start(), _ => !isRunning);
            StopCommand = new RelayCommand(_ => Stop(), _ => isRunning);
            UpdateStatus(processService.GetStatus(app));
        }

        /// <summary>Отображаемое имя приложения.</summary>
        public string Name { get; private set; }

        /// <summary>Иконка приложения.</summary>
        public ImageSource Icon { get; private set; }

        /// <summary>Приложение запущено.</summary>
        public bool IsRunning
        {
            get { return isRunning; }
            private set
            {
                if (SetProperty(ref isRunning, value, "IsRunning"))
                {
                    OnPropertyChanged("StatusText");
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        /// <summary>Текст времени работы.</summary>
        public string UptimeText
        {
            get { return uptimeText; }
            private set { SetProperty(ref uptimeText, value, "UptimeText"); }
        }

        /// <summary>Текст состояния плитки.</summary>
        public string StatusText
        {
            get
            {
                if (!IsRunning)
                {
                    return "Не запущено";
                }

                return string.IsNullOrEmpty(UptimeText)
                    ? "Запущено"
                    : "Запущено · " + UptimeText;
            }
        }

        /// <summary>Команда запуска приложения.</summary>
        public ICommand StartCommand { get; private set; }

        /// <summary>Команда остановки приложения.</summary>
        public ICommand StopCommand { get; private set; }

        /// <summary>Обновляет состояние процесса.</summary>
        public void Refresh()
        {
            ProcessInfo status = processService.GetStatus(app);
            UpdateStatus(status);
        }

        private void Start()
        {
            if (processService.Start(app))
            {
                Refresh();
            }
        }

        private void Stop()
        {
            if (processService.Stop(app))
            {
                Refresh();
            }
        }

        private void UpdateStatus(ProcessInfo status)
        {
            IsRunning = status.IsRunning;
            UptimeText = status.IsRunning ? FormatUptime(status.Uptime) : string.Empty;
        }

        private static string FormatUptime(TimeSpan uptime)
        {
            if (uptime.TotalHours >= 1)
            {
                return ((int)uptime.TotalHours) + "ч " + uptime.Minutes + "м";
            }

            if (uptime.TotalMinutes >= 1)
            {
                return ((int)uptime.TotalMinutes) + "м";
            }

            return "менее минуты";
        }

        private static ImageSource ConvertIcon(System.Drawing.Icon icon)
        {
            if (icon == null)
            {
                return null;
            }

            BitmapSource bitmap = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
    }
}
