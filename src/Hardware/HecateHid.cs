// HECATE G3 MAX 无线接收器与 USB 有线接口电量采集。
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace NPS.HecateBattery;

internal sealed class HecateHid
{
    private const ushort TargetVid = 0x35BB;
    private const ushort WirelessPid = 0xA226;
    private const ushort UsbPid = 0xA225;
    private const byte WirelessReportId = 0xD0;
    private const byte UsbReportId = 0xE0;
    private const int ReportLength = 64;
    private const int ReadWindowMs = 300;
    private const int ReadSliceMs = 250;
    private const int Attempts = 4;

    internal static readonly Guid HidInterfaceGuid =
        new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");

    internal static BatteryConnection ConnectionForPath(string path)
    {
        if (path.Contains("vid_35bb&pid_a226&mi_03&col03#", StringComparison.OrdinalIgnoreCase))
            return BatteryConnection.Wireless;
        if (path.Contains("vid_35bb&pid_a225&mi_03&col02#", StringComparison.OrdinalIgnoreCase))
            return BatteryConnection.Usb;
        return BatteryConnection.None;
    }

    public BatteryReading Poll()
    {
        var paths = EnumeratePaths();
        BatteryReading usb = PollConnection(paths, BatteryConnection.Usb);
        if (usb.State == LinkState.Ok) return usb;

        BatteryReading wireless = PollConnection(paths, BatteryConnection.Wireless);
        return wireless.State == LinkState.Ok || usb.State == LinkState.Disconnected ? wireless : usb;
    }

    private static BatteryReading PollConnection(
        List<(string Path, BatteryConnection Connection)> paths, BatteryConnection connection)
    {
        var result = new BatteryReading(-1, LinkState.Disconnected);
        ushort pid = connection == BatteryConnection.Usb ? UsbPid : WirelessPid;
        foreach (var (path, candidate) in paths)
        {
            if (candidate != connection) continue;

            if (result.State == LinkState.Disconnected)
                result = new BatteryReading(-1, LinkState.Error, connection);

            if (!MatchesDevice(path, pid) || !TryPoll(path, connection, out BatteryReading reading))
                continue;

            if (reading.State == LinkState.Ok) return reading;
            result = reading;
        }
        return result;
    }

    private static bool TryPoll(string path, BatteryConnection connection, out BatteryReading reading)
    {
        reading = default;

        // 读（overlapped）与写（同步）各开一个句柄；每次轮询结束都关闭，不长期占用设备。
        IntPtr readHandle = Native.CreateFileW(
            path,
            Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            Native.FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);

        if (readHandle == new IntPtr(-1)) return false;

        IntPtr writeHandle = Native.CreateFileW(
            path,
            Native.GENERIC_READ | Native.GENERIC_WRITE,
            Native.FILE_SHARE_READ_WRITE,
            IntPtr.Zero,
            Native.OPEN_EXISTING,
            Native.FILE_ATTRIBUTE_NORMAL,
            IntPtr.Zero);

        if (writeHandle == new IntPtr(-1))
        {
            Native.CloseHandle(readHandle);
            return false;
        }

        IntPtr readEvent = Native.CreateEventW(IntPtr.Zero, true, false, null);
        if (readEvent == IntPtr.Zero)
        {
            Native.CloseHandle(readHandle);
            Native.CloseHandle(writeHandle);
            return false;
        }

        GCHandle pinned = default;
        try
        {
            var query = new byte[ReportLength];
            query[0] = connection == BatteryConnection.Usb ? UsbReportId : WirelessReportId;
            query[1] = 0x35;
            query[2] = 0xBB;
            // USB 使用状态命令。无线延续已实测的全零载荷。
            if (connection == BatteryConnection.Usb) query[3] = 0x01;

            var report = new byte[ReportLength];
            // 异步读取可能在 P/Invoke 返回后完成，缓冲区必须固定到 I/O 收尾。
            pinned = GCHandle.Alloc(report, GCHandleType.Pinned);
            IntPtr buffer = pinned.AddrOfPinnedObject();

            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt > 0) Thread.Sleep(100);

                if (!Native.WriteFile(
                        writeHandle, query, ReportLength, out uint written, IntPtr.Zero) ||
                    written != ReportLength)
                {
                    continue;
                }

                long deadline = Environment.TickCount64 + ReadWindowMs;
                while (Environment.TickCount64 < deadline)
                {
                    int remain = (int)(deadline - Environment.TickCount64);
                    if (remain <= 0) break;

                    int got = ReadReport(readHandle, readEvent, buffer, Math.Min(remain, ReadSliceMs));
                    if (got < 0) break;
                    if (TryParseStatusReport(report.AsSpan(0, got), connection, out reading)) return true;
                }
            }

            return false;
        }
        finally
        {
            if (pinned.IsAllocated) pinned.Free();
            Native.CloseHandle(readEvent);
            Native.CloseHandle(readHandle);
            Native.CloseHandle(writeHandle);
        }
    }

    internal static bool TryParseStatusReport(
        ReadOnlySpan<byte> report, BatteryConnection connection, out BatteryReading reading)
    {
        reading = default;
        if (report.Length < 7 || report[1] != 0x35 || report[2] != 0xBB || report[6] > 100)
            return false;

        if (connection == BatteryConnection.Wireless)
        {
            if (report[0] != WirelessReportId || report[3] != 0x0A || report[5] > 1) return false;
            if (report[5] == 0)
            {
                reading = new BatteryReading(-1, LinkState.Offline, connection);
                return true;
            }

            BatteryPower wirelessPower = report.Length >= 8 && report[4] == 0
                ? ParsePowerState(report[7]) : BatteryPower.Unknown;
            reading = new BatteryReading(report[6], LinkState.Ok, connection, wirelessPower);
            return true;
        }

        if (connection != BatteryConnection.Usb || report[0] != UsbReportId || report[4] != 0 ||
            report[3] < 3 || report[3] > report.Length - 4) return false;

        // HECATE 系列的 USB 状态帧假设。G3 MAX 待实测，界面只在用户开启试用时采用。
        BatteryPower power = report[3] >= 4 ? ParsePowerState(report[7]) : BatteryPower.Unknown;
        reading = new BatteryReading(report[6], LinkState.Ok, connection, power);
        return true;
    }

    private static BatteryPower ParsePowerState(byte value) => value switch
    {
        0 => BatteryPower.Discharging,
        1 => BatteryPower.Charging,
        // 参照 G5 MAX 系列协议，G3 MAX 充满编码待验证。
        2 => BatteryPower.Full,
        _ => BatteryPower.Unknown,
    };

    private static int ReadReport(IntPtr handle, IntPtr readEvent, IntPtr buffer, int timeoutMs)
    {
        var overlapped = new Native.OVERLAPPED { hEvent = readEvent };
        Native.ResetEvent(readEvent);

        if (Native.ReadFile(handle, buffer, ReportLength, out uint got, ref overlapped))
            return (int)got;

        int error = Marshal.GetLastWin32Error();
        if (error != 997) return -1; // ERROR_IO_PENDING

        int wait = Native.WaitForSingleObject(readEvent, (uint)timeoutMs);
        if (wait != 0)
        {
            // CancelIo 只取消「调用线程发起的 I/O」；本实现读与写在同一线程，安全。
            // 若以后改成跨线程读，请换成 CancelIoEx。
            Native.CancelIo(handle);
            Native.GetOverlappedResult(handle, ref overlapped, out _, true);
            return 0;
        }

        if (!Native.GetOverlappedResult(handle, ref overlapped, out got, false))
            return -1;

        return (int)got;
    }

    private static List<(string Path, BatteryConnection Connection)> EnumeratePaths()
    {
        var found = new List<(string, BatteryConnection)>();
        foreach (string path in EnumerateRawHidPaths())
        {
            BatteryConnection connection = ConnectionForPath(path);
            if (connection != BatteryConnection.None)
                found.Add((path, connection));
        }

        return found;
    }

    internal static List<string> EnumerateRawHidPaths()
    {
        var found = new List<string>();
        Guid guid = HidInterfaceGuid;

        IntPtr set = Native.SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) return found;

        try
        {
            for (uint index = 0; ; index++)
            {
                var data = new Native.SP_DEVICE_INTERFACE_DATA();
                data.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));

                if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data))
                    break;

                Native.SetupDiGetDeviceInterfaceDetailW(
                    set, ref data, IntPtr.Zero, 0, out uint required, IntPtr.Zero);

                if (required == 0) continue;

                IntPtr buffer = Marshal.AllocHGlobal((int)required + 8);
                try
                {
                    // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize: 8 on x64, 6 on x86.
                    Marshal.WriteInt32(buffer, 0, IntPtr.Size == 8 ? 8 : 6);

                    if (!Native.SetupDiGetDeviceInterfaceDetailW(
                            set, ref data, buffer, required, out _, IntPtr.Zero))
                    {
                        continue;
                    }

                    string? path = ExtractWidePath(buffer, (int)required);
                    if (path == null) continue;

                    found.Add(path);
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }
        finally
        {
            Native.SetupDiDestroyDeviceInfoList(set);
        }

        return found;
    }

    private static string? ExtractWidePath(IntPtr buffer, int size)
    {
        // 扫描 UTF-16 的 "\\?\"（5C 00 5C 00 3F 00 5C 00），避免依赖结构体填充布局。
        for (int offset = 0; offset + 8 <= size; offset += 2)
        {
            if (Marshal.ReadByte(buffer, offset) == 0x5C &&
                Marshal.ReadByte(buffer, offset + 1) == 0x00 &&
                Marshal.ReadByte(buffer, offset + 2) == 0x5C &&
                Marshal.ReadByte(buffer, offset + 3) == 0x00 &&
                Marshal.ReadByte(buffer, offset + 4) == 0x3F &&
                Marshal.ReadByte(buffer, offset + 5) == 0x00 &&
                Marshal.ReadByte(buffer, offset + 6) == 0x5C &&
                Marshal.ReadByte(buffer, offset + 7) == 0x00)
            {
                return Marshal.PtrToStringUni(buffer + offset);
            }
        }

        return null;
    }

    private static bool MatchesDevice(string path, ushort pid)
    {
        IntPtr handle = Native.CreateFileW(
            path, 0, Native.FILE_SHARE_READ_WRITE,
            IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);

        if (handle == new IntPtr(-1)) return false;

        try
        {
            var attributes = new Native.HIDD_ATTRIBUTES();
            attributes.Size = (uint)Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));

            if (!Native.HidD_GetAttributes(handle, ref attributes)) return false;

            return attributes.VendorID == TargetVid && attributes.ProductID == pid;
        }
        finally
        {
            Native.CloseHandle(handle);
        }
    }
}
