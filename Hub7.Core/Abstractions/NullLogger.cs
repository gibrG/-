namespace Hub7.Core.Abstractions
{
    /// <summary>Заглушка логгера без вывода сообщений.</summary>
    public sealed class NullLogger : ILogger
    {
        /// <summary>Не выполняет запись.</summary>
        public void Info(string message)
        {
        }

        /// <summary>Не выполняет запись.</summary>
        public void Warn(string message)
        {
        }

        /// <summary>Не выполняет запись.</summary>
        public void Error(string message)
        {
        }
    }
}
