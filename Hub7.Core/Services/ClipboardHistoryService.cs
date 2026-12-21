using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security;
using System.Text.RegularExpressions;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Хранит историю буфера обмена с персистентностью и закреплением.</summary>
    public sealed class ClipboardHistoryService
    {
        private static readonly Regex UrlPattern =
            new Regex("^https?://", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex CodeKeywordPattern =
            new Regex(@"(^|\s)(def|function|class|namespace|using|public|private|var|const|let)\s+",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private readonly object sync = new object();
        private readonly string historyPath;
        private readonly int maxEntries;
        private readonly ILogger logger;
        private readonly DataContractJsonSerializer serializer =
            new DataContractJsonSerializer(typeof(List<ClipboardEntry>));
        private List<ClipboardEntry> entries;

        public ClipboardHistoryService()
            : this(GetDefaultPath(), 100, new NullLogger())
        {
        }

        public ClipboardHistoryService(ILogger logger)
            : this(GetDefaultPath(), 100, logger)
        {
        }

        public ClipboardHistoryService(string historyPath, int maxEntries, ILogger logger)
        {
            if (string.IsNullOrWhiteSpace(historyPath))
            {
                throw new ArgumentException("Путь к истории не задан.", "historyPath");
            }

            if (maxEntries < 1)
            {
                throw new ArgumentOutOfRangeException("maxEntries");
            }

            this.historyPath = Path.GetFullPath(historyPath);
            this.maxEntries = maxEntries;
            this.logger = logger ?? new NullLogger();
            Load();
        }

        public event EventHandler HistoryChanged;

        public ClipboardEntry Add(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            ClipboardEntry result;
            lock (sync)
            {
                List<ClipboardEntry> previous = CloneEntries(entries);
                ClipboardEntry existing = entries.Find(entry =>
                    string.Equals(entry.Text, text, StringComparison.Ordinal));
                if (existing != null)
                {
                    entries.Remove(existing);
                    existing.Timestamp = DateTime.Now;
                    existing.Preview = CreatePreview(text);
                    existing.Kind = DetectKind(text);
                    entries.Insert(0, existing);
                    result = existing;
                }
                else
                {
                    result = new ClipboardEntry
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Text = text,
                        Preview = CreatePreview(text),
                        Timestamp = DateTime.Now,
                        Kind = DetectKind(text)
                    };
                    entries.Insert(0, result);
                }

                TrimToLimit();
                SaveWithRollback(previous);
                result = Clone(result);
            }

            RaiseHistoryChanged();
            return result;
        }

        public IReadOnlyList<ClipboardEntry> GetHistory()
        {
            lock (sync)
            {
                return CloneEntries(entries).AsReadOnly();
            }
        }

        public bool Pin(string id)
        {
            return SetPinned(id, true);
        }

        public bool Unpin(string id)
        {
            return SetPinned(id, false);
        }

        public bool Remove(string id)
        {
            lock (sync)
            {
                int index = entries.FindIndex(entry =>
                    string.Equals(entry.Id, id, StringComparison.Ordinal));
                if (index < 0)
                {
                    return false;
                }

                List<ClipboardEntry> previous = CloneEntries(entries);
                entries.RemoveAt(index);
                SaveWithRollback(previous);
            }

            RaiseHistoryChanged();
            return true;
        }

        public void Clear()
        {
            lock (sync)
            {
                if (entries.Count == 0)
                {
                    return;
                }

                List<ClipboardEntry> previous = CloneEntries(entries);
                entries.Clear();
                SaveWithRollback(previous);
            }

            RaiseHistoryChanged();
        }

        public static ClipboardEntryKind DetectKind(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return ClipboardEntryKind.Unknown;
            }

            string value = text.TrimStart();
            if (UrlPattern.IsMatch(value))
            {
                return ClipboardEntryKind.Url;
            }

            if (value.IndexOf('{') >= 0 ||
                value.IndexOf(';') >= 0 ||
                value.IndexOf("<?", StringComparison.Ordinal) >= 0 ||
                value.IndexOf("#include", StringComparison.OrdinalIgnoreCase) >= 0 ||
                CodeKeywordPattern.IsMatch(value))
            {
                return ClipboardEntryKind.Code;
            }

            return ClipboardEntryKind.Text;
        }

        private static string GetDefaultPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Hub7",
                "clipboard.json");
        }

        private static string CreatePreview(string text)
        {
            return text.Length <= 100 ? text : text.Substring(0, 100);
        }

        private static ClipboardEntry Clone(ClipboardEntry entry)
        {
            return new ClipboardEntry
            {
                Id = entry.Id,
                Text = entry.Text,
                Preview = entry.Preview,
                Timestamp = entry.Timestamp,
                IsPinned = entry.IsPinned,
                Kind = entry.Kind
            };
        }

        private static List<ClipboardEntry> CloneEntries(IEnumerable<ClipboardEntry> source)
        {
            List<ClipboardEntry> copy = new List<ClipboardEntry>();
            foreach (ClipboardEntry entry in source)
            {
                copy.Add(Clone(entry));
            }

            return copy;
        }

        private void Load()
        {
            entries = new List<ClipboardEntry>();
            if (!File.Exists(historyPath))
            {
                return;
            }

            try
            {
                using (FileStream stream = File.OpenRead(historyPath))
                {
                    List<ClipboardEntry> loaded = serializer.ReadObject(stream) as List<ClipboardEntry>;
                    if (loaded != null)
                    {
                        foreach (ClipboardEntry entry in loaded)
                        {
                            if (entry == null || string.IsNullOrEmpty(entry.Id) || entry.Text == null)
                            {
                                continue;
                            }

                            entry.Preview = CreatePreview(entry.Text);
                            entries.Add(entry);
                        }
                    }
                }

                TrimToLimit();
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is SecurityException ||
                ex is SerializationException)
            {
                entries.Clear();
                logger.Error("Не удалось загрузить историю буфера \"" + historyPath + "\": " + ex.Message);
            }
        }

        private bool SetPinned(string id, bool isPinned)
        {
            lock (sync)
            {
                ClipboardEntry entry = entries.Find(candidate =>
                    string.Equals(candidate.Id, id, StringComparison.Ordinal));
                if (entry == null || entry.IsPinned == isPinned)
                {
                    return false;
                }

                List<ClipboardEntry> previous = CloneEntries(entries);
                entry.IsPinned = isPinned;
                TrimToLimit();
                SaveWithRollback(previous);
            }

            RaiseHistoryChanged();
            return true;
        }

        private void TrimToLimit()
        {
            while (entries.Count > maxEntries)
            {
                int oldestUnpinnedIndex = -1;
                for (int index = entries.Count - 1; index >= 0; index--)
                {
                    if (!entries[index].IsPinned)
                    {
                        oldestUnpinnedIndex = index;
                        break;
                    }
                }

                if (oldestUnpinnedIndex < 0)
                {
                    return;
                }

                entries.RemoveAt(oldestUnpinnedIndex);
            }
        }

        private void SaveWithRollback(List<ClipboardEntry> previous)
        {
            try
            {
                SaveLocked();
            }
            catch
            {
                entries = previous;
                throw;
            }
        }

        private void SaveLocked()
        {
            string directory = Path.GetDirectoryName(historyPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temporaryPath = historyPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    serializer.WriteObject(stream, entries);
                }

                if (!File.Exists(historyPath))
                {
                    File.Move(temporaryPath, historyPath);
                }
                else
                {
                    try
                    {
                        File.Replace(temporaryPath, historyPath, null);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Copy(temporaryPath, historyPath, true);
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                        File.Copy(temporaryPath, historyPath, true);
                        File.Delete(temporaryPath);
                    }
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException ex)
                    {
                        logger.Warn("Не удалось удалить временный файл истории: " + ex.Message);
                    }
                }
            }
        }

        private void RaiseHistoryChanged()
        {
            EventHandler handler = HistoryChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
