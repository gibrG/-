namespace Hub7.Core.Abstractions
{
    /// <summary>Минимальный интерфейс логирования.</summary>
    public interface ILogger
    {
        /// <summary>Записывает информационное сообщение.</summary>
        void Info(string message);

        /// <summary>Записывает предупреждение.</summary>
        void Warn(string message);

        /// <summary>Записывает ошибку.</summary>
        void Error(string message);
    }
}
