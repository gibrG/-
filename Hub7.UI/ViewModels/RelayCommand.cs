using System;
using System.Windows.Input;

namespace Hub7.UI.ViewModels
{
    /// <summary>Команда для привязки к элементам управления WPF.</summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object> execute;
        private readonly Predicate<object> canExecute;

        /// <summary>Создаёт команду с необязательной проверкой возможности выполнения.</summary>
        public RelayCommand(Action<object> execute, Predicate<object> canExecute = null)
        {
            if (execute == null)
            {
                throw new ArgumentNullException("execute");
            }

            this.execute = execute;
            this.canExecute = canExecute;
        }

        /// <summary>Событие изменения доступности команды.</summary>
        public event EventHandler CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }

        /// <summary>Проверяет возможность выполнения команды.</summary>
        public bool CanExecute(object parameter)
        {
            return canExecute == null || canExecute(parameter);
        }

        /// <summary>Выполняет команду.</summary>
        public void Execute(object parameter)
        {
            execute(parameter);
        }
    }
}
