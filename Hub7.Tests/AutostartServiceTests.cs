using System;
using System.IO;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class AutostartServiceTests
    {
        [Fact]
        public void SetEnabled_UpdatesRunKeyAndCanBeRemoved()
        {
            string valueName = "Hub7.Tests." + Guid.NewGuid().ToString("N");
            AutostartService service = new AutostartService(
                Path.Combine(Path.GetTempPath(), "Hub7.Tests.exe"),
                valueName);

            try
            {
                Assert.False(service.IsEnabled);

                service.SetEnabled(true);
                Assert.True(service.IsEnabled);

                service.SetEnabled(false);
                Assert.False(service.IsEnabled);
            }
            finally
            {
                service.Disable();
            }
        }
    }
}
