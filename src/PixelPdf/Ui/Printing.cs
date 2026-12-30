using System.Runtime.InteropServices;

namespace PixelPdf.Ui;

/// <summary>GTK's own print window. GirCore does not offer the call that prints a finished PDF.</summary>
static partial class Printing
{
    const string Gtk4 = "libgtk-4.so.1";

    /// <summary>GTK_DIALOG_ERROR_FAILED. The other codes mean that the window was closed.</summary>
    const int Failed = 0;

    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Error(uint Domain, int Code, nint Message);

    [LibraryImport(Gtk4)]
    private static unsafe partial void gtk_print_dialog_print_file(
        nint dialog,
        nint parent,
        nint setup,
        nint file,
        nint cancellable,
        delegate* unmanaged<nint, nint, nint, void> done,
        nint data
    );

    [LibraryImport(Gtk4)]
    private static partial int gtk_print_dialog_print_file_finish(nint dialog, nint result, out nint error);

    [LibraryImport("libglib-2.0.so.0")]
    private static partial void g_error_free(nint error);

    /// <summary>Returns when the file was handed to the printer, or the reader closed the window.</summary>
    public static async Task Print(Gtk.Window over, string path)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var file = (GObject.Object)Gio.FileHelper.NewForPath(path);
        using var dialog = Gtk.PrintDialog.New();
        unsafe
        {
            gtk_print_dialog_print_file(
                dialog.Handle.DangerousGetHandle(),
                over.Handle.DangerousGetHandle(),
                0,
                file.Handle.DangerousGetHandle(),
                0,
                &Done,
                GCHandle.ToIntPtr(GCHandle.Alloc(done))
            );
        }
        await done.Task;
        GC.KeepAlive(file);
    }

    [UnmanagedCallersOnly]
    static void Done(nint dialog, nint result, nint data)
    {
        var waiting = GCHandle.FromIntPtr(data);
        var done = (TaskCompletionSource)waiting.Target!;
        gtk_print_dialog_print_file_finish(dialog, result, out var error);
        if (error != 0 && Marshal.PtrToStructure<Error>(error) is { Code: Failed } problem)
            done.SetException(new IOException(Marshal.PtrToStringUTF8(problem.Message)));
        else
            done.SetResult();
        if (error != 0)
            g_error_free(error);
        waiting.Free();
    }
}
