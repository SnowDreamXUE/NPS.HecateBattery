// INPHIC IN9 PRO V2 receiver passive battery reports.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NPS.HecateBattery;

internal sealed class InphicHid : IDisposable
{
    private const ushort TargetVid = 0x1D57;
    private const ushort TargetPid = 0xFA65;
    private const string TargetPath = "vid_1d57&pid_fa65&mi_02&col03#";
    private const int StaleAfterMs = 8_000;
    private const int ReadTimeoutMs = 2_000;
    private const int ReadTimedOut = -2;
    private static readonly BatteryReading Disconnected = new(
        -1, LinkState.Disconnected, BatteryConnection.InphicReceiver);

    private readonly Action<BatteryReading>? _onReading;
    private readonly CancellationTokenSource _stop = new();
    private readonly Thread _reader;
    private long _lastReport;
    private int _disposed;

    public InphicHid(Action<BatteryReading>? onReading = null)
    {
        _onReading = onReading;
        _reader = new Thread(ReadLoop)
        {
            IsBackground = true,
            Name = "INPHIC battery listener",
        };
        _reader.Start();
    }

    internal static BatteryConnection ConnectionForPath(string path) =>
        path.Contains(TargetPath, StringComparison.OrdinalIgnoreCase)
            ? BatteryConnection.InphicReceiver
            : BatteryConnection.None;

    internal static bool TryParseReport(ReadOnlySpan<byte> report, out BatteryReading reading)
    {
        reading = default;
        if (report.Length != 5 || report[0] != 0x03 || report[1] != 0x77 ||
            report[2] != 0x41 || report[3] != 0x01 || report[4] > 100)
            return false;

        reading = new BatteryReading(report[4], LinkState.Ok, BatteryConnection.InphicReceiver);
        return true;
    }

    private void ReadLoop()
    {
        bool announcedDisconnected = false;

        while (!_stop.IsCancellationRequested)
        {
            IntPtr handle;
            try
            {
                handle = OpenReceiver();
            }
            catch
            {
                PublishDisconnected(ref announcedDisconnected);
                _stop.Token.WaitHandle.WaitOne(2_000);
                continue;
            }
            if (handle == new IntPtr(-1))
            {
                PublishDisconnected(ref announcedDisconnected);
                _stop.Token.WaitHandle.WaitOne(2_000);
                continue;
            }

            try
            {
                announcedDisconnected = false;
                ReadReports(handle, ref announcedDisconnected);
            }
            catch
            {
                PublishDisconnected(ref announcedDisconnected);
            }
            finally
            {
                Native.CloseHandle(handle);
            }

            if (!_stop.IsCancellationRequested)
                _stop.Token.WaitHandle.WaitOne(1_000);
        }
    }

    private void ReadReports(IntPtr handle, ref bool announcedDisconnected)
    {
        IntPtr eventHandle = Native.CreateEventW(IntPtr.Zero, true, false, null);
        if (eventHandle == IntPtr.Zero)
        {
            PublishDisconnected(ref announcedDisconnected);
            return;
        }

        try
        {
            var report = new byte[5];
            while (!_stop.IsCancellationRequested)
            {
                int count = ReadReport(handle, eventHandle, report);
                if (count != ReadTimedOut && count <= 0)
                {
                    if (!_stop.IsCancellationRequested)
                        PublishDisconnected(ref announcedDisconnected);
                    return;
                }

                if (count == ReadTimedOut || !TryParseReport(report.AsSpan(0, count), out BatteryReading reading))
                {
                    if (_lastReport == 0 || Environment.TickCount64 - _lastReport >= StaleAfterMs)
                        PublishDisconnected(ref announcedDisconnected);
                    continue;
                }

                _lastReport = Environment.TickCount64;
                announcedDisconnected = false;
                _onReading?.Invoke(reading);
            }
        }
        finally
        {
            Native.CloseHandle(eventHandle);
        }
    }

    private void PublishDisconnected(ref bool announcedDisconnected)
    {
        _lastReport = 0;
        if (announcedDisconnected) return;
        announcedDisconnected = true;
        _onReading?.Invoke(Disconnected);
    }

    private static IntPtr OpenReceiver()
    {
        foreach (string path in HecateHid.EnumerateRawHidPaths())
        {
            if (ConnectionForPath(path) == BatteryConnection.None) continue;

            IntPtr handle = Native.CreateFileW(
                path, Native.GENERIC_READ, Native.FILE_SHARE_READ_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (handle == new IntPtr(-1)) continue;

            var attributes = new Native.HIDD_ATTRIBUTES
            {
                Size = (uint)Marshal.SizeOf<Native.HIDD_ATTRIBUTES>(),
            };
            if (Native.HidD_GetAttributes(handle, ref attributes) &&
                attributes.VendorID == TargetVid && attributes.ProductID == TargetPid)
                return handle;

            Native.CloseHandle(handle);
        }

        return new IntPtr(-1);
    }

    private int ReadReport(IntPtr handle, IntPtr eventHandle, byte[] report)
    {
        Native.ResetEvent(eventHandle);
        var overlapped = new Native.OVERLAPPED { hEvent = eventHandle };
        GCHandle pinned = GCHandle.Alloc(report, GCHandleType.Pinned);
        try
        {
            if (Native.ReadFile(handle, pinned.AddrOfPinnedObject(), (uint)report.Length,
                    out uint count, ref overlapped))
                return count > 0 ? (int)count : -1;

            int error = Marshal.GetLastWin32Error();
            if (error != 997) return -1;

            int waitTimeout = ReadTimeoutMs;
            if (_lastReport > 0)
            {
                long remaining = StaleAfterMs - (Environment.TickCount64 - _lastReport);
                waitTimeout = (int)Math.Clamp(remaining, 1, ReadTimeoutMs);
            }

            int wait = Native.WaitForSingleObject(eventHandle, (uint)waitTimeout);
            if (wait == 258)
            {
                Native.CancelIoEx(handle, ref overlapped);
                bool completed = Native.GetOverlappedResult(handle, ref overlapped, out count, true);
                if (completed && count > 0) return (int)count;
                return _stop.IsCancellationRequested ? -1 : ReadTimedOut;
            }

            if (wait != 0)
            {
                Native.CancelIoEx(handle, ref overlapped);
                Native.GetOverlappedResult(handle, ref overlapped, out _, true);
                return -1;
            }

            if (!Native.GetOverlappedResult(handle, ref overlapped, out count, false))
                return -1;

            return count > 0 ? (int)count : -1;
        }
        finally
        {
            pinned.Free();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _reader.Join();
        _stop.Dispose();
    }
}
