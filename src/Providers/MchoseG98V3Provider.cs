
using System;
using System.Collections.Generic;
using System.Threading;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    /// <summary>
    /// MCHOSE G98 V3 2.4G battery provider.
    /// VID/PID: 3837:1015
    /// UsagePage: FF80, Usage: 0001
    /// Report ID: 4D
    /// Report length: 64
    /// </summary>
    public sealed class MchoseG98V3Provider : IDeviceProvider
    {
        private const ushort VendorId = 0x3837;
        private const ushort ProductId = 0x1015;
        private const ushort UsagePage = 0xFF80;
        private const ushort Usage = 0x0001;
        private const byte ReportId = 0x4D;
        private const int ReportLength = 64;

        private static int _sequence = 0;

        public string Name
        {
            get { return "MCHOSE G98 V3"; }
        }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> result = new List<DeviceInfo>();

            if (catalog == null)
                return result;

            foreach (HidDeviceInfo h in catalog)
            {
                if (h.VendorId != VendorId ||
                    h.ProductId != ProductId ||
                    h.UsagePage != UsagePage ||
                    h.Usage != Usage)
                    continue;

                if (h.InputReportLength != ReportLength ||
                    h.OutputReportLength != ReportLength)
                    continue;

                result.Add(new DeviceInfo
                {
                    Id = "3837:1015:MCHOSE_G98_V3",
                    Name = "MCHOSE G98 V3 2.4G",
                    Brand = "MCHOSE",
                    Model = "G98 V3",
                    ShortModel = "G98 V3",
                    Kind = DeviceKind.Keyboard,
                    VendorId = VendorId,
                    ProductId = ProductId,
                    HidPath = h.Path,
                    ProviderName = Name
                });
            }

            return result;
        }

        public DeviceReading Read(DeviceInfo d)
        {
            if (d == null || string.IsNullOrEmpty(d.HidPath))
                return Offline("HID 路徑無效");

            try
            {
                using (HidSession session =
                    new HidSession(d.HidPath, ReportLength, ReportLength))
                {
                    session.Flush(20);

                    byte sequence = NextSequence();
                    byte[] tx = BuildRequest(sequence);

                    if (!session.Write(tx, 500))
                        return Offline("HID 指令傳送失敗");

                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        byte[] rx = session.Read(700);

                        if (rx == null || rx.Length < 11)
                            continue;

                        int percent;
                        bool charging;

                        if (!TryParseResponse(
                            rx, sequence, out percent, out charging))
                            continue;

                        return new DeviceReading
                        {
                            Percent = percent,
                            Online = true,
                            Sleeping = false,
                            Charging = charging,
                            UpdatedAt = DateTime.Now,
                            Detail = "2.4G",
                            Raw = ToHex(rx)
                        };
                    }

                    return Offline("等待 G98 V3 電量回應逾時");
                }
            }
            catch (Exception ex)
            {
                return Offline(ex.Message);
            }
        }

        private static byte NextSequence()
        {
            int value = Interlocked.Increment(ref _sequence);
            value &= 0xFF;

            if (value == 0)
            {
                value = Interlocked.Increment(ref _sequence);
                value &= 0xFF;
            }

            return (byte)value;
        }

        private static byte[] BuildRequest(byte sequence)
        {
            byte[] tx = new byte[ReportLength];

            tx[0] = ReportId;
            tx[1] = 0x01;
            tx[2] = 0x03;
            tx[3] = 0x00;
            tx[4] = 0x04;
            tx[5] = 0x09;
            tx[6] = 0x00;
            tx[7] = sequence;
            tx[8] = Checksum(tx, 1, 7);

            return tx;
        }

        private static byte Checksum(
            byte[] data, int offset, int count)
        {
            byte value = 0;

            for (int i = 0; i < count; i++)
                value ^= data[offset + i];

            return (byte)(value ^ 0x01);
        }

        private static bool TryParseResponse(
            byte[] rx,
            byte expectedSequence,
            out int percent,
            out bool charging)
        {
            percent = 0;
            charging = false;

            if (rx == null || rx.Length < 11)
                return false;

            if (rx[0] != ReportId)
                return false;

            if (rx[1] != 0x01 ||
                rx[2] != 0x03 ||
                rx[3] != 0x02 ||
                rx[4] != 0x04 ||
                rx[5] != 0x09 ||
                rx[6] != 0x00)
                return false;

            if (rx[7] != expectedSequence)
                return false;

            if (rx[8] > 1)
                return false;

            int battery = rx[9];

            if (battery < 0 || battery > 100)
                return false;

            byte check = Checksum(rx, 1, 9);

            if (rx[10] != check)
                return false;

            percent = battery;
            charging = (rx[8] == 1);

            return true;
        }

        private static DeviceReading Offline(string error)
        {
            return new DeviceReading
            {
                Online = false,
                Sleeping = false,
                Error = error
            };
        }

        private static string ToHex(byte[] data)
        {
            if (data == null)
                return "";

            return BitConverter.ToString(data).Replace("-", " ");
        }
    }
}
