#if GODOT_IOS
using System.Runtime.InteropServices;

namespace DynamiteUniverse.Ui;

// Godot's NativeAOT target uses net9.0 without the .NET iOS workload. UIKit's add-only
// API keeps the photo library private and reports completion asynchronously.
internal static class IosScorePhotos
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string UIKit = "/System/Library/Frameworks/UIKit.framework/UIKit";

    [DllImport(ObjC)] private static extern nint objc_getClass(string name);
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC)] private static extern nint objc_allocateClassPair(nint parent, string name, nuint size);
    [DllImport(ObjC)] private static extern void objc_registerClassPair(nint type);
    [DllImport(ObjC)] private static extern void objc_disposeClassPair(nint type);
    [DllImport(ObjC)] private static extern byte class_addMethod(nint type, nint method, nint implementation, string signature);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint method);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint method, nint arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint target, nint method, nint bytes, nuint count);
    [DllImport(UIKit)] private static extern void UIImageWriteToSavedPhotosAlbum(nint image, nint receiver, nint method, nint context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Completion(nint self, nint selector, nint image, nint error, nint context);

    // The class and its IMP must remain valid for the application's lifetime.
    private static readonly Completion Callback = Completed;
    private static readonly nint Selector = sel_registerName("duImage:didFinishSavingWithError:contextInfo:");
    private static readonly Lazy<nint> Receiver = new(CreateReceiver);

    private static nint CreateReceiver()
    {
        nint type = objc_allocateClassPair(objc_getClass("NSObject"), "DUScorePhotoReceiver", 0);
        if (type == 0) throw new InvalidOperationException("无法创建相册回调");
        if (class_addMethod(type, Selector, Marshal.GetFunctionPointerForDelegate(Callback), "v@:@@^v") == 0)
        {
            objc_disposeClassPair(type);
            throw new InvalidOperationException("无法绑定相册回调");
        }
        objc_registerClassPair(type);
        var instance = Send(type, sel_registerName("new"));
        return instance != 0 ? instance : throw new InvalidOperationException("无法初始化相册回调");
    }

    internal static Task Append(byte[] png)
    {
        var buffer = GCHandle.Alloc(png, GCHandleType.Pinned);
        nint data;
        try
        {
            data = Send(objc_getClass("NSData"), sel_registerName("dataWithBytes:length:"),
                buffer.AddrOfPinnedObject(), (nuint)png.Length);
        }
        finally { buffer.Free(); }
        nint image = data == 0 ? 0 : Send(objc_getClass("UIImage"), sel_registerName("imageWithData:"), data);
        if (image == 0) throw new IOException("相册无法读取成绩图");
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handle = GCHandle.Alloc(result);
        try { UIImageWriteToSavedPhotosAlbum(image, Receiver.Value, Selector, GCHandle.ToIntPtr(handle)); }
        catch { handle.Free(); throw; }
        return result.Task;
    }

    private static void Completed(nint self, nint selector, nint image, nint error, nint context)
    {
        var handle = GCHandle.FromIntPtr(context);
        var result = (TaskCompletionSource)handle.Target!;
        handle.Free();
        if (error == 0) result.TrySetResult();
        else result.TrySetException(new IOException("无法添加成绩图到相册"));
    }
}
#endif
