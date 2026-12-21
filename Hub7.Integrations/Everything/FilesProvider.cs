using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Integrations.Everything
{
    /// <summary>Ищет файлы через Everything SDK или его консольный клиент.</summary>
    public sealed class FilesProvider : ISearchProvider
    {
        private const int ResultLimit = 50;
        private static readonly object SdkLock = new object();
        private readonly string dllPath;
        private readonly string cliPath;
        private readonly ILogger logger;
        private int unavailableNotificationSent;

        public event Action<string> SearchUnavailable;

        public FilesProvider(Hub7Settings settings, ILogger logger)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            this.logger = logger ?? new NullLogger();
            dllPath = ExpandPath(settings.EverythingDllPath, "Everything64.dll");
            cliPath = ExpandPath(settings.EverythingCliPath, "es.exe");
        }

        public string Name
        {
            get { return "Files"; }
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(
                    (IReadOnlyList<SearchResultItem>)new List<SearchResultItem>());
            }

            return Task.Run<IReadOnlyList<SearchResultItem>>(
                () => SearchSynchronously(query, cancellationToken),
                cancellationToken);
        }

        private IReadOnlyList<SearchResultItem> SearchSynchronously(string query, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsEverythingRunning())
            {
                List<SearchResultItem> sdkResults;
                if (TrySearchSdk(query, cancellationToken, out sdkResults))
                {
                    return sdkResults;
                }
            }
            else
            {
                logger.Warn("Everything не найден или не запущен.");
            }

            List<SearchResultItem> cliResults = TrySearchCli(query, cancellationToken);
            if (cliResults != null)
            {
                return cliResults;
            }

            logger.Warn("Поиск файлов недоступен: Everything SDK и es.exe не найдены.");
            NotifyUnavailable();
            return new List<SearchResultItem>();
        }

        private void NotifyUnavailable()
        {
            if (Interlocked.Exchange(ref unavailableNotificationSent, 1) != 0)
            {
                return;
            }

            Action<string> handler = SearchUnavailable;
            if (handler != null)
            {
                handler("Поиск файлов недоступен: Everything и es.exe не найдены.");
            }
        }

        private bool TrySearchSdk(
            string query,
            CancellationToken cancellationToken,
            out List<SearchResultItem> results)
        {
            results = null;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                logger.Warn("Everything SDK доступен только в Windows.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            {
                logger.Warn("Everything64.dll не найден: " + dllPath);
                return false;
            }

            lock (SdkLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IntPtr library = LoadLibrary(dllPath);
                if (library == IntPtr.Zero)
                {
                    logger.Warn("Не удалось загрузить Everything64.dll: " + Marshal.GetLastWin32Error());
                    return false;
                }

                try
                {
                    EverythingSetSearch setSearch = GetFunction<EverythingSetSearch>(library, "Everything_SetSearchW");
                    EverythingQuery queryFunction = GetFunction<EverythingQuery>(library, "Everything_QueryW");
                    EverythingGetNumResults getCount =
                        GetFunction<EverythingGetNumResults>(library, "Everything_GetNumResults");
                    EverythingGetResultFullPathName getPath =
                        GetFunction<EverythingGetResultFullPathName>(library, "Everything_GetResultFullPathNameW");

                    setSearch(query);
                    if (!queryFunction(true))
                    {
                        logger.Warn("Запрос Everything SDK завершился ошибкой.");
                        return false;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    uint count = Math.Min(getCount(), ResultLimit);
                    results = new List<SearchResultItem>((int)count);
                    for (uint index = 0; index < count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        StringBuilder path = new StringBuilder(32768);
                        if (getPath(index, path, (uint)path.Capacity) > 0)
                        {
                            results.Add(CreateFileResult(path.ToString()));
                        }
                    }

                    return true;
                }
                catch (EntryPointNotFoundException ex)
                {
                    logger.Warn("В Everything64.dll отсутствует функция SDK: " + ex.Message);
                    return false;
                }
                catch (BadImageFormatException ex)
                {
                    logger.Warn("Разрядность Everything64.dll не подходит: " + ex.Message);
                    return false;
                }
                catch (SEHException ex)
                {
                    logger.Warn("Ошибка Everything SDK: " + ex.Message);
                    return false;
                }
                finally
                {
                    FreeLibrary(library);
                }
            }
        }

        private List<SearchResultItem> TrySearchCli(string query, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(cliPath) || !File.Exists(cliPath))
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = cliPath,
                    Arguments = "-n " + ResultLimit + " " + QuoteArgument(query),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (Process process = Process.Start(startInfo))
                {
                    if (process == null)
                    {
                        logger.Warn("Не удалось запустить es.exe.");
                        return new List<SearchResultItem>();
                    }

                    Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> errorTask = process.StandardError.ReadToEndAsync();
                    using (cancellationToken.Register(() =>
                    {
                        try
                        {
                            if (!process.HasExited)
                            {
                                process.Kill();
                            }
                        }
                        catch (InvalidOperationException)
                        {
                        }
                    }))
                    {
                        process.WaitForExit();
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    string output = outputTask.GetAwaiter().GetResult();
                    string error = errorTask.GetAwaiter().GetResult();
                    if (process.ExitCode != 0)
                    {
                        logger.Warn("es.exe завершился с кодом " + process.ExitCode + ": " + error.Trim());
                        return new List<SearchResultItem>();
                    }

                    List<SearchResultItem> results = new List<SearchResultItem>();
                    using (StringReader reader = new StringReader(output))
                    {
                        string path;
                        while ((path = reader.ReadLine()) != null && results.Count < ResultLimit)
                        {
                            if (!string.IsNullOrWhiteSpace(path))
                            {
                                results.Add(CreateFileResult(path.Trim()));
                            }
                        }
                    }

                    return results;
                }
            }
            catch (Win32Exception ex)
            {
                logger.Warn("Не удалось запустить es.exe: " + ex.Message);
                return new List<SearchResultItem>();
            }
            catch (IOException ex)
            {
                logger.Warn("Ошибка чтения результата es.exe: " + ex.Message);
                return new List<SearchResultItem>();
            }
            catch (InvalidOperationException ex)
            {
                logger.Warn("Ошибка выполнения es.exe: " + ex.Message);
                return new List<SearchResultItem>();
            }
        }

        private bool IsEverythingRunning()
        {
            try
            {
                Process[] processes = Process.GetProcessesByName("Everything");
                try
                {
                    return processes.Length > 0;
                }
                finally
                {
                    foreach (Process process in processes)
                    {
                        process.Dispose();
                    }
                }
            }
            catch (Win32Exception ex)
            {
                logger.Warn("Не удалось проверить процесс Everything: " + ex.Message);
                return false;
            }
            catch (InvalidOperationException ex)
            {
                logger.Warn("Не удалось проверить процесс Everything: " + ex.Message);
                return false;
            }
        }

        private SearchResultItem CreateFileResult(string path)
        {
            return new SearchResultItem
            {
                Id = "file:" + path,
                Title = Path.GetFileName(path),
                Subtitle = path,
                Kind = SearchResultKind.File,
                Score = 25,
                Action = _ =>
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    }
                    catch (Win32Exception ex)
                    {
                        logger.Error("Не удалось открыть файл \"" + path + "\": " + ex.Message);
                    }
                }
            };
        }

        private static string ExpandPath(string configuredPath, string fileName)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                return Environment.ExpandEnvironmentVariables(configuredPath);
            }

            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return Path.Combine(programFiles, "Everything", fileName);
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static T GetFunction<T>(IntPtr library, string name) where T : class
        {
            IntPtr address = GetProcAddress(library, name);
            if (address == IntPtr.Zero)
            {
                throw new EntryPointNotFoundException(name);
            }

            return Marshal.GetDelegateForFunctionPointer(address, typeof(T)) as T;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate void EverythingSetSearch([MarshalAs(UnmanagedType.LPWStr)] string search);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private delegate bool EverythingQuery([MarshalAs(UnmanagedType.Bool)] bool wait);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint EverythingGetNumResults();

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate uint EverythingGetResultFullPathName(
            uint index,
            StringBuilder buffer,
            uint bufferLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);
    }
}
