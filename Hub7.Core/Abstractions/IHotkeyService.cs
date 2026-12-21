using System;

namespace Hub7.Core.Abstractions
{
    /// <summary>Регистрирует глобальные сочетания клавиш.</summary>
    public interface IHotkeyService : IDisposable
    {
        bool Register(string id, string gesture, Action callback);

        void Unregister(string id);

        void UnregisterAll();
    }
}
