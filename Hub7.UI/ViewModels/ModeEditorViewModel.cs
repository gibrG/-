using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    /// <summary>Редактирование режимов и их действий.</summary>
    public sealed class ModeEditorViewModel : ObservableObject
    {
        private readonly Hub7Config config;
        private readonly ConfigService configService;
        private readonly ILogger logger;
        private Mode selectedMode;
        private ModeAction selectedAction;
        private string urlsText;
        private string errorMessage;

        public ModeEditorViewModel(Hub7Config config, ConfigService configService, ILogger logger)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.logger = logger ?? new NullLogger();

            Modes = new ObservableCollection<Mode>(
                config.Modes == null ? Enumerable.Empty<Mode>() : config.Modes.Select(CloneMode));
            Actions = new ObservableCollection<ModeAction>();
            ActionTypes = new ObservableCollection<ActionType>(Enum.GetValues(typeof(ActionType)).Cast<ActionType>());

            AddModeCommand = new RelayCommand(_ => AddMode());
            RemoveModeCommand = new RelayCommand(_ => RemoveMode(), _ => SelectedMode != null);
            AddActionCommand = new RelayCommand(_ => AddAction(), _ => SelectedMode != null);
            RemoveActionCommand = new RelayCommand(_ => RemoveAction(), _ => SelectedAction != null);
            SaveCommand = new RelayCommand(_ => Save());

            SelectedMode = Modes.FirstOrDefault();
        }

        public event Action<Hub7Config> Saved;

        public ObservableCollection<Mode> Modes { get; private set; }

        public ObservableCollection<ModeAction> Actions { get; private set; }

        public ObservableCollection<ActionType> ActionTypes { get; private set; }

        public Mode SelectedMode
        {
            get { return selectedMode; }
            set
            {
                if (SetProperty(ref selectedMode, value))
                {
                    Actions.Clear();
                    if (value != null)
                    {
                        if (value.Actions == null)
                        {
                            value.Actions = new System.Collections.Generic.List<ModeAction>();
                        }

                        foreach (ModeAction action in value.Actions)
                        {
                            Actions.Add(action);
                        }
                    }

                    SelectedAction = Actions.FirstOrDefault();
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public ModeAction SelectedAction
        {
            get { return selectedAction; }
            set
            {
                if (SetProperty(ref selectedAction, value))
                {
                    UrlsText = value == null || value.Urls == null
                        ? string.Empty
                        : string.Join(Environment.NewLine, value.Urls);
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public string UrlsText
        {
            get { return urlsText; }
            set
            {
                if (SetProperty(ref urlsText, value) && SelectedAction != null)
                {
                    SelectedAction.Urls = (value ?? string.Empty)
                        .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(url => url.Trim())
                        .Where(url => url.Length > 0)
                        .ToList();
                }
            }
        }

        public string ErrorMessage
        {
            get { return errorMessage; }
            private set { SetProperty(ref errorMessage, value); }
        }

        public ICommand AddModeCommand { get; private set; }

        public ICommand RemoveModeCommand { get; private set; }

        public ICommand AddActionCommand { get; private set; }

        public ICommand RemoveActionCommand { get; private set; }

        public ICommand SaveCommand { get; private set; }

        private void AddMode()
        {
            Mode mode = new Mode
            {
                Id = "mode-" + Guid.NewGuid().ToString("N"),
                Name = "Новый режим",
                Hotkey = "Ctrl+Alt+1"
            };
            Modes.Add(mode);
            SelectedMode = mode;
        }

        private static Mode CloneMode(Mode mode)
        {
            return new Mode
            {
                Id = mode.Id,
                Name = mode.Name,
                Hotkey = mode.Hotkey,
                Actions = mode.Actions == null
                    ? new System.Collections.Generic.List<ModeAction>()
                    : mode.Actions.Select(action => new ModeAction
                    {
                        Type = action.Type,
                        Target = action.Target,
                        ProfileId = action.ProfileId,
                        VpnConfigId = action.VpnConfigId,
                        VpnState = action.VpnState,
                        Playlist = action.Playlist,
                        Args = action.Args,
                        Urls = action.Urls == null
                            ? new System.Collections.Generic.List<string>()
                            : action.Urls.ToList()
                    }).ToList()
            };
        }

        private void RemoveMode()
        {
            int index = Modes.IndexOf(SelectedMode);
            Modes.Remove(SelectedMode);
            SelectedMode = Modes.Count == 0 ? null : Modes[Math.Min(index, Modes.Count - 1)];
        }

        private void AddAction()
        {
            ModeAction action = new ModeAction { Type = ActionType.Launch };
            SelectedMode.Actions.Add(action);
            Actions.Add(action);
            SelectedAction = action;
        }

        private void RemoveAction()
        {
            SelectedMode.Actions.Remove(SelectedAction);
            Actions.Remove(SelectedAction);
            SelectedAction = Actions.FirstOrDefault();
        }

        private void Save()
        {
            config.Modes = Modes.ToList();
            ValidationResult validation = configService.Validate(config);
            if (!validation.IsValid)
            {
                ErrorMessage = string.Join(Environment.NewLine, validation.Errors);
                return;
            }

            try
            {
                configService.Save(config);
                ErrorMessage = string.Empty;
                Action<Hub7Config> saved = Saved;
                if (saved != null)
                {
                    saved(configService.Load());
                }
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось сохранить режимы: " + ex.Message);
                ErrorMessage = ex.Message;
            }
        }
    }
}
