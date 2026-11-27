using System.Runtime.InteropServices;
using System.Text;

namespace HyperProsz;

internal sealed class PrismSpeech : IDisposable
{
    private const string Library = "prism.dll";
    private const CallingConvention PrismConvention = CallingConvention.Cdecl;
    private const DllImportSearchPath Search =
        DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.SafeDirectories;
    private const ulong NvdaBackend = 0x89CC19C5C4AC1A56;
    private readonly object gate = new();
    private IntPtr context;
    private IntPtr backend;
    private bool disposed;
    private bool libraryUnavailable;

    public int Speak(string text)
    {
        lock (gate)
        {
            if (disposed || string.IsNullOrWhiteSpace(text))
                return 10;
            if (libraryUnavailable)
                return 11;
            if (!IsUserDesktop())
                return 12;

            try
            {
                if (context == IntPtr.Zero)
                    context = prism_init(IntPtr.Zero);
                if (context == IntPtr.Zero)
                    return 13;

                if (backend == IntPtr.Zero)
                {
                    backend = prism_registry_create(context, NvdaBackend);
                    if (backend == IntPtr.Zero)
                        return 14;
                    int initError = prism_backend_initialize(backend);
                    if (initError != 0)
                    {
                        prism_backend_free(backend);
                        backend = IntPtr.Zero;
                        return 20 + initError;
                    }
                }
                int errorCode = prism_backend_speak(backend, text, false);
                if (errorCode == 0)
                    return 0;

                // Reacquire the NVDA backend on the next event if the screen reader restarts.
                prism_backend_free(backend);
                backend = IntPtr.Zero;
                return 20 + errorCode;
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                libraryUnavailable = true;
                return 11;
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            if (backend != IntPtr.Zero)
                prism_backend_free(backend);
            if (context != IntPtr.Zero)
                prism_shutdown(context);
        }
    }

    private static bool IsUserDesktop()
    {
        const int ReadObjects = 1;
        const int Name = 2;
        IntPtr desktop = OpenInputDesktop(0, false, ReadObjects);
        if (desktop == IntPtr.Zero)
            return false;

        try
        {
            var name = new StringBuilder(64);
            return GetUserObjectInformationW(desktop, Name, name, name.Capacity * sizeof(char), out _) &&
                name.ToString().Equals("Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(desktop); }
    }

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern IntPtr prism_init(IntPtr config);

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern void prism_shutdown(IntPtr context);

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern IntPtr prism_registry_create(IntPtr context, ulong id);

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern void prism_backend_free(IntPtr backend);

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern int prism_backend_initialize(IntPtr backend);

    [DllImport(Library, CallingConvention = PrismConvention)]
    [DefaultDllImportSearchPaths(Search)]
    private static extern int prism_backend_speak(IntPtr backend,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string text, [MarshalAs(UnmanagedType.I1)] bool interrupt);

    [DllImport("user32.dll")]
    private static extern IntPtr OpenInputDesktop(int flags, bool inherit, int accessMask);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool GetUserObjectInformationW(IntPtr desktop, int index, StringBuilder buffer, int size,
        out int needed);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);
}
