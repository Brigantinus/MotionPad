/* * * * * * * * * * * * * * * * * * * * * * * * * * *
 * === Notes ===
 * 
 * - When using the Toshiba Stack,
 *   Use WriteFile with 22 byte reports
 *   
 * - When On Windows 8 & 10 with MS Stack,
 *   Use WriteFile with minimum report size
 *   
 * - When On Windows 7 or lower with MS Stack,
 *   Use SetOutputReport (does not work with TR/Pro)
 *   
 * * * * * * * * * * * * * * * * * * * * * * * * * * */

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using static Shared.Windows.NativeImports;
using NintrollerLib;

namespace Shared.Windows
{
    public class WinBtStream : CommonStream
    {
        #region Members
        public static bool OverrideSharingMode = false;
        public static FileShare OverridenFileShare = FileShare.None;
        public static bool ForceToshibaMode = false;

        protected string _hidPath;
        protected SafeFileHandle _fileHandle;
        protected FileStream _fileStream;
        protected object _writerBlock;
        #endregion

        #region Properties
        /// <summary>
        /// Set to None to have exclusive access to the controller.
        /// Otherwise set to ReadWrite.
        /// </summary>
        public FileShare SharingMode { get; set; } = FileShare.ReadWrite;

        /// <summary>
        /// Set if the user is using the Toshiba Bluetooth Stack
        /// </summary>
        public static bool UseToshiba { get; set; }

        /// <summary>
        /// Set to use the WriteFile method (allows use with the Microsoft Bluetooth Stack)
        /// </summary>
        public bool UseWriteFile { get; set; }

        /// <summary>
        /// Set when using to use 22 byte reports when sending data (use with Toshiba Stack or Set_Output_Report)
        /// </summary>
        public bool UseFullReportSize { get; set; }
        #endregion

        public enum BtStack
        {
            Microsoft,
            Toshiba,
            Other
        }

        static WinBtStream()
        {
            // When true, Windows Stack is enabled
            //var a = BluetoothEnableDiscovery(IntPtr.Zero, true);
        }

        public WinBtStream(string path)
        {
            UseToshiba = ForceToshibaMode;// || !BluetoothEnableDiscovery(IntPtr.Zero, true);

            // Default Windows 8/10 to ReadWrite (non exclusive)
            if (Environment.OSVersion.Version.Major > 6 
                || (Environment.OSVersion.Version.Major == 6 && Environment.OSVersion.Version.Minor == 2)) // temp
            {
                SharingMode = FileShare.ReadWrite;
                UseWriteFile = true;

                // A certian build of Windows 10 seems to have fixed the FileShare.None issue
                //if (Environment.OSVersion.Version.Major == 10 &&
                //    Environment.OSVersion.Version.Build >= 10586/* &&
                //    Environment.OSVersion.Version.Build < 14393*/)
                //{
                //    SharingMode = FileShare.None;
                //}
            }
            else
            {
                SharingMode = FileShare.None;
                UseFullReportSize = true;
            }

            // Determine if using the Toshiba Stack
            if (UseToshiba)
            {
                SharingMode = FileShare.None;
                UseFullReportSize = true;
                UseWriteFile = true;
            }
            
            _hidPath = path;
            _writerBlock = new object();
        }

        public WinBtStream(string path, BtStack btStack) : this(path)
        {
            if (btStack == BtStack.Toshiba)
            {
                UseFullReportSize = true;
                UseWriteFile = true;
            }
        }

        public WinBtStream(string path, BtStack btStack, FileShare sharingMode) : this(path, btStack)
        {
            SharingMode = sharingMode;
        }

        public override bool OpenConnection()
        {
            if (string.IsNullOrWhiteSpace(_hidPath))
            {
                return false;
            }

            try
            {
                if (OverrideSharingMode)
                {
                    _fileHandle = CreateFile(_hidPath, FileAccess.ReadWrite, OverridenFileShare, IntPtr.Zero, FileMode.Open, EFileAttributes.Overlapped, IntPtr.Zero);
                }
                else
                {
                    // Open the file handle with the specified sharing mode and an overlapped file attribute flag for asynchronous operation
                    _fileHandle = CreateFile(_hidPath, FileAccess.ReadWrite, SharingMode, IntPtr.Zero, FileMode.Open, EFileAttributes.Overlapped, IntPtr.Zero);
                }
                _fileStream = new FileStream(_fileHandle, FileAccess.ReadWrite, 22, true);
            }
            catch (Exception)
            {
                _fileHandle = null;
                // If we were tring to get exclusive access try again
                if (SharingMode == FileShare.None)
                {
                    SharingMode = FileShare.ReadWrite;
                    return OpenConnection();
                }

                return false;
            }

            return true;
        }

        public static BtStack CheckBtStack(SP_DEVINFO_DATA data)
        {
            // Assume it is the Microsoft Stack
            BtStack resultStack = BtStack.Microsoft;
            IntPtr parentDeviceInfo = IntPtr.Zero;
            SP_DEVINFO_DATA parentData = new SP_DEVINFO_DATA();
            parentData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));

            int status = 0;
            int problemNum = 0;

            var result = CM_Get_DevNode_Status(ref status, ref problemNum, (int)data.DevInst, 0);

            if (result != 0) return resultStack; // Failed

            uint parentDevice;

            result = CM_Get_Parent(out parentDevice, data.DevInst, 0);

            if (result != 0) return resultStack; // Failed

            char[] parentId = new char[200];

            result = CM_Get_Device_ID(parentDevice, parentId, 200, 0);

            if (result != 0) return resultStack; // Failed

            string id = new string(parentId).Replace("\0", "");

            Guid g = Guid.Empty;
            HidD_GetHidGuid(out g);
            parentDeviceInfo = SetupDiCreateDeviceInfoList(ref g, IntPtr.Zero);

            // TODO: This fails, something not right
            bool success = SetupDiOpenDeviceInfo(parentDeviceInfo, id, IntPtr.Zero, 0, ref parentData);

            if (success)
            {
                int requiredSize = 0;
                ulong devicePropertyType;

                DEVPROPKEY requestedKey = new DEVPROPKEY();
                requestedKey.fmtid = new Guid(0xa8b865dd, 0x2e3d, 0x4094, 0xad, 0x97, 0xe5, 0x93, 0xa7, 0xc, 0x75, 0xd6);
                requestedKey.pid = 9;

                SetupDiGetDeviceProperty(parentDeviceInfo, parentData, requestedKey, out devicePropertyType, null, 0, out requiredSize, 0);

                char[] buffer = new char[requiredSize];
                success = SetupDiGetDeviceProperty(parentDeviceInfo, parentData, requestedKey, out devicePropertyType, buffer, requiredSize, out requiredSize, 0);

                if (success)
                {
                    string classProvider = new string(buffer);
                    classProvider = classProvider.Replace("\0", "");
                    if (classProvider == "TOSHIBA")
                    {
                        // Toshiba Stack
                        resultStack = BtStack.Toshiba;
                    }
                }

                SetupDiDestroyDeviceInfoList(parentDeviceInfo);
            }
            else
            {
                var error = GetLastError();
                SetupDiDestroyDeviceInfoList(parentDeviceInfo);
            }

            return resultStack;
        }

        public static List<DeviceInfo> GetPaths()
        {
            var result = new List<DeviceInfo>();
            Guid guid;
            int index = 0;
            SafeFileHandle handle;

            // Get GUID of the HID class
            HidD_GetHidGuid(out guid);

            // handle for HID devices
            IntPtr hDevInfo = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, (uint)(DIGCF.DeviceInterface | DIGCF.Present));

            SP_DEVICE_INTERFACE_DATA diData = new SP_DEVICE_INTERFACE_DATA();
            diData.cbSize = Marshal.SizeOf(diData);

            // Step through all devices
            while (SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, index, ref diData))
            {
                uint size;

                // Get Device Buffer Size
                SetupDiGetDeviceInterfaceDetail(hDevInfo, ref diData, IntPtr.Zero, 0, out size, IntPtr.Zero);

                // Create Detail Struct
                SP_DEVICE_INTERFACE_DETAIL_DATA diDetail = new SP_DEVICE_INTERFACE_DETAIL_DATA();
                diDetail.size = (uint)(IntPtr.Size == 8 ? 8 : 5);// 4 + Marshal.SystemDefaultCharSize);

                SP_DEVINFO_DATA deviceInfoData = new SP_DEVINFO_DATA();
                deviceInfoData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));

                // Populate Detail Struct
                if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref diData, ref diDetail, size, out size, ref deviceInfoData))
                {
                    // Open read/write handle
                    handle = CreateFile(diDetail.devicePath, FileAccess.ReadWrite, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open, EFileAttributes.Overlapped, IntPtr.Zero);

                    // Create Attributes Structure
                    HIDD_ATTRIBUTES attrib = new HIDD_ATTRIBUTES();
                    attrib.Size = Marshal.SizeOf(attrib);

                    // Populate Attributes
                    var hidHandle = handle.DangerousGetHandle();
                    if (HidD_GetAttributes(hidHandle, ref attrib))
                    {
                        // Check if this is a compatable device
                        if (attrib.VendorID == 0x057e && (attrib.ProductID == 0x0306 || attrib.ProductID == 0x0330))
                        {
                            // TODO: Debug
                            //var associatedStack = CheckBtStack(deviceInfoData);
                            //var associatedStack = BtStack.Microsoft;

                            //var associatedStack = BluetoothEnableDiscovery(IntPtr.Zero, true) ? BtStack.Microsoft : BtStack.Toshiba;
                            //
                            //if (!AssociatedStack.ContainsKey(diDetail.devicePath))
                            //{
                            //    AssociatedStack.Add(diDetail.devicePath, associatedStack);
                            //}

                            var nintrollerType = attrib.ProductID == 0x0330 ? ControllerType.ProController : ControllerType.Wiimote;
                            var newDeviceInfo = new DeviceInfo
                            {
                                DevicePath = diDetail.devicePath,
                                Type = nintrollerType,                                
                                VID = attrib.VendorID.ToString("X4"),
                                PID = attrib.ProductID.ToString("X4")
                            };

                            result.Add(newDeviceInfo);
                        }
                    }

                    handle.Close();
                }
                else
                {
                    // Failed
                }

                index += 1;
            }

            // Clean Up
            SetupDiDestroyDeviceInfoList(hDevInfo);

            return result;
        }

        #region System.IO.Stream Properties
        public override bool CanRead { get { return _fileStream?.CanRead ?? false; } }

        public override bool CanWrite { get { return _fileStream?.CanWrite ?? false; } }

        public override bool CanSeek { get { return _fileStream?.CanSeek ?? false; } }

        public override long Length { get { return _fileStream?.Length ?? 0; } }

        public override long Position
        {
            get
            {
                return _fileStream?.Position ?? 0;
            }

            set
            {
                if (_fileStream != null)
                    _fileStream.Position = value;
            }
        }
        #endregion

        #region System.IO.Stream Methods
        public override void Close()
        {
            _fileStream?.Close();
            _fileHandle?.Close();
        }

        public override IAsyncResult BeginRead(byte[] buffer, int offset, int count, AsyncCallback callback, object state)
        {
            return _fileStream?.BeginRead(buffer, 0, count, callback, state);
        }

        public override int EndRead(IAsyncResult asyncResult)
        {
            // TODO: Handle device not connected
            return _fileStream?.EndRead(asyncResult) ?? -1;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            System.Diagnostics.Debug.WriteLine("Writing: " + BitConverter.ToString(buffer));

            if (UseFullReportSize)
            {
                var buf = new byte[22];
                buffer.CopyTo(buf, 0);
                buffer = buf;
            }

            lock (_writerBlock)
            {
                if (UseWriteFile)
                {
                    WriteFileBlocking(buffer);

                    // Example for async and callback
                    //bool success = WriteFileEx(_fileHandle.DangerousGetHandle(), buffer, out written, ref nativeOverlap, 
                    //    (errorCode, bytesTransfered, nativeOver) =>
                    //{
                    //    System.Diagnostics.Debug.Write(errorCode);
                    //});
                }
                else
                {
                    _fileStream?.Write(buffer, 0, buffer.Length);
                    // Should we even bother using SetOutputReport?
                }
            }
        }

        /// <summary>
        /// Overlapped WriteFile that waits for completion (up to 8s, then cancels).
        ///
        /// The handle is also wrapped in an async FileStream, which binds it to the .NET thread
        /// pool's I/O completion port. A completion for this hand-made OVERLAPPED must NOT be
        /// posted there: .NET (Core) would try to map it back to a managed Overlapped object and
        /// crash with an AccessViolationException. Setting the low bit of hEvent tells Windows
        /// to skip the completion-port notification (the event itself is still signaled).
        ///
        /// The buffer and OVERLAPPED stay pinned/allocated until the write is finished or
        /// cancelled, so the kernel never touches memory the GC has moved or freed.
        /// </summary>
        private void WriteFileBlocking(byte[] buffer)
        {
            const int ERROR_IO_PENDING = 997;
            var dh = _fileHandle.DangerousGetHandle();

            using (var doneEvent = new ManualResetEvent(false))
            {
                var bufferPin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                IntPtr overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());

                try
                {
                    var nativeOverlap = new NativeOverlapped
                    {
                        EventHandle = new IntPtr(doneEvent.SafeWaitHandle.DangerousGetHandle().ToInt64() | 1)
                    };
                    Marshal.StructureToPtr(nativeOverlap, overlapped, false);

                    bool success = WriteFileOverlapped(dh, bufferPin.AddrOfPinnedObject(), (uint)buffer.Length, IntPtr.Zero, overlapped);
                    if (!success && Marshal.GetLastWin32Error() == ERROR_IO_PENDING)
                    {
                        if (!doneEvent.WaitOne(8000))
                        {
                            CancelIoEx(dh, overlapped);
                        }

                        // Returns once the write completed or the cancellation took effect, so it's
                        // safe to release the buffer and OVERLAPPED afterwards.
                        GetOverlappedResult(dh, overlapped, out _, true);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(overlapped);
                    bufferPin.Free();
                }
            }
        }

        public override void WriteByte(byte value)
        {
            System.Diagnostics.Debug.WriteLine("Writing single byte");
            throw new NotSupportedException();
        }

        public override void Flush()
        {
            System.Diagnostics.Debug.WriteLine("Flushing");
            throw new NotImplementedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            System.Diagnostics.Debug.WriteLine("Seeking");
            throw new NotImplementedException();
        }

        public override void SetLength(long value)
        {
            System.Diagnostics.Debug.WriteLine("Setting Length");
            throw new NotImplementedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            System.Diagnostics.Debug.WriteLine("Read");
            throw new NotImplementedException();
        }
        #endregion
    }
}
