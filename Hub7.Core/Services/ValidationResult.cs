using System.Collections.Generic;

namespace Hub7.Core.Services
{
    /// <summary>Результат проверки конфигурации.</summary>
    public sealed class ValidationResult
    {
        /// <summary>Ошибки валидации.</summary>
        public List<string> Errors { get; private set; }

        /// <summary>Указывает, прошёл ли конфиг проверку.</summary>
        public bool IsValid
        {
            get { return Errors.Count == 0; }
        }

        /// <summary>Создаёт пустой результат валидации.</summary>
        public ValidationResult()
        {
            Errors = new List<string>();
        }

        /// <summary>Создаёт результат с указанными ошибками.</summary>
        public ValidationResult(List<string> errors)
        {
            Errors = errors ?? new List<string>();
        }
    }
}
