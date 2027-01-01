// INPHIC IN9 PRO V2 USB and 8K receiver passive battery reports.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NPS.HecateBattery;

internal sealed class InphicHid : IDisposable
{
    private const ushort TargetVid = 0x1D57;
    private const ushort UsbPid = 0x2277;
    private const ushort ReceiverPid = 0xFA65;
    private const int StaleAfterMs = 8_000;
    private const int ReadTimeoutMs = 2_000;
    private const int ReadTimedOut = -2;
    private static readonly BatterySnapshot Disconnected = new(
        new BatteryReading(-1, LinkState.Disconnected), 0);

    private readonly Action<BatterySnapshot> _onSnapshot;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _snapshotLock = new();
    private readonly Thread _usbReader;
    private readonly Thread _receiverReader;
    private BatterySnapshot? _usbSnapshot;
    private BatterySnapshot? _receiverSnapshot;
    private BatterySnapshot? _published;
    private int _disposed;

    public InphicHid(Action<BatterySnapshot> onSnapshot)
    {
        _onSnapshot = onSnapshot;
        _usbReader = StartReader(BatteryConnection.InphicUsb);
        _receiverReader = StartReader(BatteryConnection.InphicReceiver);
    }

    private Thread StartReader(BatteryConnection connection)
    {
        var reader = new Thread(() => ReadLoop(connection))
        {
            IsBackground = true,
            Name = $"INPHIC battery listener ({connection})",
        };
        reader.Start();
        return reader;
    }

    internal static bool TryParseReport(ReadOnlySpan<byte> report, BatteryConnection connection,
        out BatteryReading reading)
    {
        reading = default;
        if (report.Length != 5 || report[0] != 0x03 || report[1] != 0x77 ||
            report[2] != 0x41 || report[4] > 100)
            return false;

        BatteryPower power = report[3] switch
        {
            0x01 => BatteryPower.Discharging,
            0x02 => BatteryPower.Full,
            0x03 => BatteryPower.Charging,
            _ => BatteryPower.Unknown,
        };
        if (power == BatteryPower.Unknown) return false;

        // A full report can retain the percentage last measured before charging.
        int level = power == BatteryPower.Full ? 100 : report[4];
        reading = new BatteryReading(level, LinkState.Ok, connection, power);
        return true;
    }

    private void ReadLoop(BatteryConnection connection)
    {
        while (!_stop.IsCancellationRequested)
        {
            IntPtr handle = new(-1);
            try
            {
                handle = OpenConnection(connection);
                if (handle != new IntPtr(-1)) ReadReports(handle, connection);
            }
            catch
            {
                // Re-enumerate after transient HID failures or device removal.
            }
            finally
            {
                if (handle != new IntPtr(-1)) Native.CloseHandle(handle);
            }

            Publish(connection, null);
            _stop.Token.WaitHandle.WaitOne(handle == new IntPtr(-1) ? 2_000 : 1_000);
        }
    }

    private void ReadReports(IntPtr handle, BatteryConnection connection)
    {
        IntPtr eventHandle = Native.CreateEventW(IntPtr.Zero, true, false, null);
        if (eventHandle == IntPtr.Zero) return;

        try
        {
            var report = new byte[5];
            long? lastReport = null;
            while (!_stop.IsCancellationRequested)
            {
                int timeout = ReadTimeoutMs;
                if (lastReport.HasValue)
                {
                    long remaining = StaleAfterMs - (Environment.TickCount64 - lastReport.Value);
                    timeout = (int)Math.Clamp(remaining, 1, ReadTimeoutMs);
                }

                int count = ReadReport(handle, eventHandle, report, timeout);
                if (count != ReadTimedOut && count <= 0) return;

                if (count > 0 && TryParseReport(report.AsSpan(0, count), connection, out BatteryReading reading))
                {
                    lastReport = Environment.TickCount64;
                    Publish(connection, new BatterySnapshot(reading, DateTime.UtcNow.Ticks));
                }
                else if (lastReport.HasValue && Environment.TickCount64 - lastReport.Value >= StaleAfterMs)
                {
                    lastReport = null;
                    Publish(connection, null);
                }
            }
        }
        finally
        {
            Native.CloseHandle(eventHandle);
        }
    }

    private void Publish(BatteryConnection connection, BatterySnapshot? snapshot)
    {
        lock (_snapshotLock)
        {
            if (_stop.IsCancellationRequested) return;
            if (connection == BatteryConnection.InphicUsb)
                _usbSnapshot = snapshot;
            else
                _receiverSnapshot = snapshot;

            BatterySnapshot selected = _usbSnapshot ?? _receiverSnapshot ?? Disconnected;
            if (ReferenceEquals(selected, _published)) return;
            _published = selected;
            _onSnapshot(selected);
        }
    }

    private static IntPtr OpenConnection(BatteryConnection connection)
    {
        ushort productId = connection == BatteryConnection.InphicUsb ? UsbPid : ReceiverPid;
        string targetPath = $"vid_{TargetVid:x4}&pid_{productId:x4}&mi_02&col03#";
        foreach (string path in HecateHid.EnumerateRawHidPaths())
        {
            if (!path.Contains(targetPath, StringComparison.OrdinalIgnoreCase)) continue;

            IntPtr handle = Native.CreateFileW(
                path, Native.GENERIC_READ, Native.FILE_SHARE_READ_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (handle == new IntPtr(-1)) continue;

            var attributes = new Native.HIDD_ATTRIBUTES
            {
                Size = (uint)Marshal.SizeOf<Native.HIDD_ATTRIBUTES>(),
            };
            if (Native.HidD_GetAttributes(handle, ref attributes) &&
                attributes.VendorID == TargetVid && attributes.ProductID == productId)
                return handle;

            Native.CloseHandle(handle);
        }

        return new IntPtr(-1);
    }

    private int ReadReport(IntPtr handle, IntPtr eventHandle, byte[] report, int timeout)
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

            int wait = Native.WaitForSingleObject(eventHandle, (uint)timeout);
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
        _usbReader.Join();
        _receiverReader.Join();
        _stop.Dispose();
    }
}
