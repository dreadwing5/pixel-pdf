using System.Runtime.InteropServices;
using System.Text;

namespace PixelPdf.Pdf;

/// <summary>The part of PDFium's C interface that the app uses. Only <see cref="Engine"/>'s thread may call it.</summary>
static unsafe partial class Native
{
    const string Lib = "pdfium";

    [StructLayout(LayoutKind.Sequential)]
    public struct SizeF
    {
        public float Width,
            Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF
    {
        public float Left,
            Top,
            Right,
            Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointF
    {
        public float X,
            Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Quad
    {
        public float X1,
            Y1,
            X2,
            Y2,
            X3,
            Y3,
            X4,
            Y4;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FileWrite
    {
        public int Version;
        public delegate* unmanaged<FileWrite*, void*, uint, int> Write;
    }

    [DllImport(Lib)]
    public static extern void FPDF_InitLibrary();

    [DllImport(Lib)]
    public static extern nint FPDF_LoadDocument([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport(Lib)]
    public static extern void FPDF_CloseDocument(nint doc);

    [DllImport(Lib)]
    public static extern uint FPDF_GetLastError();

    [DllImport(Lib)]
    public static extern int FPDF_GetPageCount(nint doc);

    [DllImport(Lib)]
    public static extern int FPDF_GetPageSizeByIndexF(nint doc, int page, out SizeF size);

    [DllImport(Lib)]
    public static extern nint FPDF_LoadPage(nint doc, int page);

    [DllImport(Lib)]
    public static extern void FPDF_ClosePage(nint page);

    [DllImport(Lib)]
    public static extern int FPDFPage_GetRotation(nint page);

    [DllImport(Lib)]
    public static extern int FPDF_GetPageBoundingBox(nint page, out RectF rect);

    [DllImport(Lib)]
    public static extern nint FPDFBitmap_CreateEx(int width, int height, int format, void* pixels, int stride);

    [DllImport(Lib)]
    public static extern int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, uint colour);

    [DllImport(Lib)]
    public static extern void FPDFBitmap_Destroy(nint bitmap);

    [DllImport(Lib)]
    public static extern void FPDF_RenderPageBitmap(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);

    [DllImport(Lib)]
    public static extern nint FPDFText_LoadPage(nint page);

    [DllImport(Lib)]
    public static extern void FPDFText_ClosePage(nint text);

    [DllImport(Lib)]
    public static extern int FPDFText_CountChars(nint text);

    [DllImport(Lib)]
    public static extern uint FPDFText_GetUnicode(nint text, int index);

    [DllImport(Lib)]
    public static extern int FPDFText_GetLooseCharBox(nint text, int index, out RectF box);

    [DllImport(Lib)]
    public static extern nint FPDFBookmark_GetFirstChild(nint doc, nint bookmark);

    [DllImport(Lib)]
    public static extern nint FPDFBookmark_GetNextSibling(nint doc, nint bookmark);

    [DllImport(Lib)]
    public static extern uint FPDFBookmark_GetTitle(nint bookmark, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern nint FPDFBookmark_GetDest(nint doc, nint bookmark);

    [DllImport(Lib)]
    public static extern nint FPDFBookmark_GetAction(nint bookmark);

    [DllImport(Lib)]
    public static extern nint FPDFAction_GetDest(nint doc, nint action);

    [DllImport(Lib)]
    public static extern uint FPDFAction_GetURIPath(nint doc, nint action, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern int FPDFDest_GetDestPageIndex(nint doc, nint dest);

    [DllImport(Lib)]
    public static extern int FPDFDest_GetLocationInPage(nint dest, out int hasX, out int hasY, out int hasZoom, out float x, out float y, out float zoom);

    [DllImport(Lib)]
    public static extern int FPDFLink_Enumerate(nint page, ref int position, out nint link);

    [DllImport(Lib)]
    public static extern nint FPDFLink_GetDest(nint doc, nint link);

    [DllImport(Lib)]
    public static extern nint FPDFLink_GetAction(nint link);

    [DllImport(Lib)]
    public static extern int FPDFLink_GetAnnotRect(nint link, out RectF rect);

    [DllImport(Lib)]
    public static extern uint FPDF_GetPageLabel(nint doc, int page, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern uint FPDF_GetMetaText(nint doc, [MarshalAs(UnmanagedType.LPUTF8Str)] string tag, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern int FPDF_SaveAsCopy(nint doc, FileWrite* target, uint flags);

    [DllImport(Lib)]
    public static extern int FPDFPage_CountObjects(nint page);

    [DllImport(Lib)]
    public static extern nint FPDFPage_GetObject(nint page, int index);

    [DllImport(Lib)]
    public static extern int FPDFPageObj_GetType(nint item);

    [DllImport(Lib)]
    public static extern int FPDFPageObj_GetBounds(nint item, out float left, out float bottom, out float right, out float top);

    [DllImport(Lib)]
    public static extern int FPDFFormObj_CountObjects(nint form);

    [DllImport(Lib)]
    public static extern nint FPDFFormObj_GetObject(nint form, uint index);

    [DllImport(Lib)]
    public static extern nint FPDFPage_CreateAnnot(nint page, int subtype);

    [DllImport(Lib)]
    public static extern int FPDFPage_GetAnnotCount(nint page);

    [DllImport(Lib)]
    public static extern nint FPDFPage_GetAnnot(nint page, int index);

    [DllImport(Lib)]
    public static extern void FPDFPage_CloseAnnot(nint annot);

    [DllImport(Lib)]
    public static extern int FPDFPage_RemoveAnnot(nint page, int index);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetSubtype(nint annot);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_AddInkStroke(nint annot, PointF* points, nuint count);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetColor(nint annot, int type, uint r, uint g, uint b, uint a);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetColor(nint annot, int type, out uint r, out uint g, out uint b, out uint a);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_AppendAttachmentPoints(nint annot, in Quad quad);

    [DllImport(Lib)]
    public static extern nuint FPDFAnnot_CountAttachmentPoints(nint annot);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetAttachmentPoints(nint annot, nuint index, out Quad quad);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetRect(nint annot, in RectF rect);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetRect(nint annot, out RectF rect);

    [DllImport(Lib)]
    public static extern uint FPDFAnnot_GetInkListCount(nint annot);

    [DllImport(Lib)]
    public static extern uint FPDFAnnot_GetInkListPath(nint annot, uint path, PointF* points, uint length);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetBorder(nint annot, float horizontal, float vertical, float width);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetBorder(nint annot, out float horizontal, out float vertical, out float width);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_HasKey(nint annot, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);

    [DllImport(Lib)]
    public static extern uint FPDFAnnot_GetStringValue(nint annot, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetStringValue(
        nint annot,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
        [MarshalAs(UnmanagedType.LPWStr)] string value
    );

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetAP(nint annot, int mode, [MarshalAs(UnmanagedType.LPWStr)] string value);

    [DllImport(Lib)]
    public static extern uint FPDFAnnot_GetAP(nint annot, int mode, void* buffer, uint length);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_GetFlags(nint annot);

    [DllImport(Lib)]
    public static extern int FPDFAnnot_SetFlags(nint annot, int flags);

    [DllImport(Lib)]
    public static extern int FPDF_GetFormType(nint doc);

    [DllImport(Lib)]
    public static extern nint FPDFDOC_InitFormFillEnvironment(nint doc, void* info);

    [DllImport(Lib)]
    public static extern void FPDFDOC_ExitFormFillEnvironment(nint form);

    [DllImport(Lib)]
    public static extern void FORM_OnAfterLoadPage(nint page, nint form);

    [DllImport(Lib)]
    public static extern void FORM_OnBeforeClosePage(nint page, nint form);

    [DllImport(Lib)]
    public static extern int FORM_OnMouseMove(nint form, nint page, int modifier, double x, double y);

    [DllImport(Lib)]
    public static extern int FORM_OnLButtonDown(nint form, nint page, int modifier, double x, double y);

    [DllImport(Lib)]
    public static extern int FORM_OnLButtonUp(nint form, nint page, int modifier, double x, double y);

    [DllImport(Lib)]
    public static extern int FORM_OnKeyDown(nint form, nint page, int key, int modifier);

    [DllImport(Lib)]
    public static extern int FORM_OnChar(nint form, nint page, int letter, int modifier);

    [DllImport(Lib)]
    public static extern int FORM_ForceToKillFocus(nint form);

    [DllImport(Lib)]
    public static extern void FPDF_FFLDraw(nint form, nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);

    [DllImport(Lib)]
    public static extern void FPDF_SetFormFieldHighlightColor(nint form, int type, uint colour);

    [DllImport(Lib)]
    public static extern void FPDF_SetFormFieldHighlightAlpha(nint form, byte alpha);

    [DllImport(Lib)]
    public static extern int FPDFPage_HasFormFieldAtPoint(nint form, nint page, double x, double y);

    public delegate uint Fill(void* buffer, uint length);

    /// <summary>Reads a UTF-16 text through one of PDFium's "ask for the length, then fill" functions.</summary>
    public static string Text(Fill read)
    {
        var length = read(null, 0);
        if (length < 2)
            return "";
        var bytes = new byte[length];
        fixed (byte* p = bytes)
            read(p, length);
        return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
    }

    public static string Annotated(nint annot, string key) =>
        FPDFAnnot_HasKey(annot, key) == 0 ? "" : Text((b, n) => FPDFAnnot_GetStringValue(annot, key, b, n));
}
