// 仅在测试项目中代替 WinUI 平台服务。定时器由测试手动触发，不依赖系统时间。
namespace Microsoft.UI.Dispatching
{
    public sealed class DispatcherQueue
    {
        public static DispatcherQueue GetForCurrentThread() => new();

        public static DispatcherQueueTimer? LastTimer { get; private set; }

        public DispatcherQueueTimer CreateTimer() => LastTimer = new();
    }

    public class DispatcherQueueTimer
    {
        public TimeSpan Interval { get; set; }
        public bool IsRunning { get; private set; }
        public event Action<DispatcherQueueTimer, object>? Tick;

        public void Start() => IsRunning = true;
        public void Stop() => IsRunning = false;

        public void Fire()
        {
            if (IsRunning)
            {
                Tick?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}

namespace Microsoft.UI.Xaml
{
    public sealed class DispatcherTimer : Dispatching.DispatcherQueueTimer
    {
    }
}

namespace Microsoft.UI.Xaml.Media.Imaging
{
    public sealed class BitmapImage
    {
        public Uri? UriSource { get; set; }
        public event Action<object, object>? ImageFailed;

        public void Fail() => ImageFailed?.Invoke(this, EventArgs.Empty);
    }
}

namespace Microsoft.Windows.ApplicationModel.Resources
{
    public sealed class ResourceLoader
    {
        public ResourceLoader()
        {
        }

        public ResourceLoader(string filePath, string resourceMap)
        {
        }

        public static string GetDefaultResourceFilePath() => "resources.pri";

        public string GetString(string key) => key;
    }
}
