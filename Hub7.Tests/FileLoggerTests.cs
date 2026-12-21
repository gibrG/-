using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class FileLoggerTests : IDisposable
    {
        private readonly string directory;

        public FileLoggerTests()
        {
            directory = Path.Combine(Path.GetTempPath(), "Hub7.FileLoggerTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [Fact]
        public void WritesAllLevelsWithTimestampAndLevel()
        {
            FileLogger logger = new FileLogger(directory);

            logger.Info("started");
            logger.Warn("warning");
            logger.Error("failed");

            string[] lines = File.ReadAllLines(logger.CurrentLogFilePath);
            Assert.Equal(3, lines.Length);
            Assert.Matches(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\] \[INFO\] started$", lines[0]);
            Assert.Contains("[WARN] warning", lines[1]);
            Assert.Contains("[ERROR] failed", lines[2]);
        }

        [Fact]
        public void ConstructorDeletesLogFilesOlderThanRetentionPeriod()
        {
            string oldLog = Path.Combine(directory, "hub7-20200101.log");
            string recentLog = Path.Combine(directory, "hub7-20200102.log");
            File.WriteAllText(oldLog, "old");
            File.WriteAllText(recentLog, "recent");
            File.SetLastWriteTime(oldLog, DateTime.Now.AddDays(-8));

            new FileLogger(directory, 7);

            Assert.False(File.Exists(oldLog));
            Assert.True(File.Exists(recentLog));
        }

        [Fact]
        public void ConcurrentWritesAreSerializedWithoutLosingLines()
        {
            FileLogger logger = new FileLogger(directory);

            Parallel.For(0, 8, worker =>
            {
                for (int index = 0; index < 100; index++)
                {
                    logger.Info(worker + ":" + index);
                }
            });

            string[] lines = File.ReadAllLines(logger.CurrentLogFilePath);
            Assert.Equal(800, lines.Length);
            Assert.All(lines, line => Assert.Matches(
                new Regex(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\] \[INFO\] \d+:\d+$"),
                line));
        }

        public void Dispose()
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
