using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Hub7.UI.ViewModels
{
    /// <summary>Базовый объект с уведомлением об изменении свойств.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        /// <summary>Событие изменения свойства.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Уведомляет подписчиков об изменении свойства.</summary>
        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        /// <summary>Изменяет значение свойства и вызывает уведомление.</summary>
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (object.Equals(field, value))
            {
                return false;
            }

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
