using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.Integrations.Minecraft;

namespace Hub7.UI
{
    public partial class MinecraftWindow : Window, INotifyPropertyChanged
    {
        private readonly ConfigService configService;
        private readonly McProfileService profileService;
        private readonly McBackupService backupService;
        private readonly McCrashParser crashParser;
        private readonly McGitSyncService gitSyncService;
        private readonly ILogger logger;
        private readonly Action<Hub7Config> configUpdated;
        private McProfile selectedProfile;
        private string selectedBackup;
        private string output;
        private string statusText;

        public MinecraftWindow(
            ConfigService configService,
            McProfileService profileService,
            McBackupService backupService,
            McCrashParser crashParser,
            McGitSyncService gitSyncService,
            ILogger logger,
            Action<Hub7Config> configUpdated)
        {
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.profileService = profileService ?? throw new ArgumentNullException("profileService");
            this.backupService = backupService ?? throw new ArgumentNullException("backupService");
            this.crashParser = crashParser ?? throw new ArgumentNullException("crashParser");
            this.gitSyncService = gitSyncService ?? throw new ArgumentNullException("gitSyncService");
            this.logger = logger ?? new NullLogger();
            this.configUpdated = configUpdated;
            Profiles = new ObservableCollection<McProfile>(profileService.List());
            Backups = new ObservableCollection<string>();
            InitializeComponent();
            DataContext = this;
            SelectedProfile = Profiles.FirstOrDefault();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<McProfile> Profiles { get; private set; }

        public ObservableCollection<string> Backups { get; private set; }

        public McProfile SelectedProfile
        {
            get { return selectedProfile; }
            set
            {
                selectedProfile = value;
                Notify("SelectedProfile");
                RefreshBackups();
            }
        }

        public string SelectedBackup
        {
            get { return selectedBackup; }
            set { selectedBackup = value; Notify("SelectedBackup"); }
        }

        public string Output
        {
            get { return output; }
            set { output = value; Notify("Output"); }
        }

        public string StatusText
        {
            get { return statusText; }
            set { statusText = value; Notify("StatusText"); }
        }

        private void OnNewProfile(object sender, RoutedEventArgs e)
        {
            McProfile profile = new McProfile
            {
                Id = "mc-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                Name = "Новый профиль",
                Directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    ".minecraft")
            };
            Profiles.Add(profile);
            SelectedProfile = profile;
        }

        private void OnSaveProfile(object sender, RoutedEventArgs e)
        {
            RunSafely(() =>
            {
                profileService.Save(SelectedProfile);
                Hub7Config config = configService.Load();
                if (configUpdated != null) configUpdated(config);
                StatusText = "Профиль сохранён.";
                RefreshProfiles();
            });
        }

        private void OnDeleteProfile(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile == null) return;
            if (MessageBox.Show(this, "Удалить профиль из Hub7? Файлы Minecraft не удаляются.",
                    "Minecraft", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            RunSafely(() =>
            {
                profileService.Delete(SelectedProfile.Id);
                Hub7Config config = configService.Load();
                if (configUpdated != null) configUpdated(config);
                RefreshProfiles();
                StatusText = "Профиль удалён.";
            });
        }

        private void OnLaunchProfile(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile == null) return;
            RunSafely(() =>
            {
                bool started = profileService.LaunchProfile(SelectedProfile, CancellationToken.None)
                    .GetAwaiter().GetResult();
                StatusText = started
                    ? "Запуск профиля отправлен."
                    : "Не удалось запустить. Проверьте путь к Java/Launcher и журнал.";
            });
        }

        private void OnCreateBackup(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile == null) return;
            RunSafely(() =>
            {
                string path = backupService.CreateBackup(SelectedProfile, 10);
                StatusText = "Создан архив: " + path;
                RefreshBackups();
                SelectedBackup = path;
            });
        }

        private void OnRefreshBackups(object sender, RoutedEventArgs e)
        {
            RefreshBackups();
        }

        private void OnRestoreBackup(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile == null || string.IsNullOrWhiteSpace(SelectedBackup)) return;
            if (MessageBox.Show(this,
                    "Файлы из архива будут восстановлены поверх текущих миров; отсутствующие файлы не удаляются. Продолжить?",
                    "Откат миров", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            RunSafely(() =>
            {
                backupService.RestoreBackup(SelectedProfile, SelectedBackup);
                StatusText = "Миры восстановлены (объединение с текущей папкой).";
            });
        }

        private void OnParseCrash(object sender, RoutedEventArgs e)
        {
            if (SelectedProfile == null) return;
            RunSafely(() =>
            {
                string root = Environment.ExpandEnvironmentVariables(SelectedProfile.Directory ?? string.Empty);
                string latest = Path.Combine(root, "logs", "latest.log");
                if (!File.Exists(latest))
                {
                    string crashFolder = Path.Combine(root, "crash-reports");
                    latest = Directory.Exists(crashFolder)
                        ? Directory.GetFiles(crashFolder, "*.txt").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                        : null;
                }
                if (string.IsNullOrWhiteSpace(latest))
                    throw new FileNotFoundException("Не найден latest.log или crash-report для этого профиля.");
                CrashReport report = crashParser.ParseFile(latest);
                Output = report.Summary + Environment.NewLine +
                         "Причина: " + (report.Cause ?? "не определена") + Environment.NewLine +
                         string.Join(Environment.NewLine, report.Suggestions);
                StatusText = "Источник: " + latest;
            });
        }

        private void OnGitStatus(object sender, RoutedEventArgs e) { RunGit(() => gitSyncService.StatusAsync(SelectedProfile.GitRepoPath, CancellationToken.None)); }
        private void OnGitPull(object sender, RoutedEventArgs e) { RunGit(() => gitSyncService.PullAsync(SelectedProfile.GitRepoPath, CancellationToken.None)); }
        private void OnGitPush(object sender, RoutedEventArgs e) { RunGit(() => gitSyncService.PushAsync(SelectedProfile.GitRepoPath, CancellationToken.None)); }

        private void RunGit(Func<System.Threading.Tasks.Task<McGitSyncResult>> operation)
        {
            if (SelectedProfile == null) return;
            RunSafely(() =>
            {
                McGitSyncResult result = operation().GetAwaiter().GetResult();
                Output = (result.Output ?? string.Empty) + Environment.NewLine + (result.Error ?? string.Empty);
                StatusText = result.Success ? "Git: выполнено." : "Git завершился с ошибкой (код " + result.ExitCode + ").";
                if (!result.Success) logger.Warn("Git sync failed: " + result.Error);
            });
        }

        private void RefreshBackups()
        {
            Backups.Clear();
            if (SelectedProfile == null) return;
            foreach (string path in backupService.ListBackups(SelectedProfile.Id))
                Backups.Add(path);
            SelectedBackup = Backups.FirstOrDefault();
        }

        private void RefreshProfiles()
        {
            string selectedId = SelectedProfile == null ? null : SelectedProfile.Id;
            Profiles.Clear();
            foreach (McProfile profile in profileService.List()) Profiles.Add(profile);
            SelectedProfile = Profiles.FirstOrDefault(profile =>
                string.Equals(profile.Id, selectedId, StringComparison.OrdinalIgnoreCase)) ?? Profiles.FirstOrDefault();
        }

        private void RunSafely(Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                StatusText = ex.Message;
                logger.Error("Ошибка окна Minecraft: " + ex.Message);
            }
        }

        private void Notify(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
