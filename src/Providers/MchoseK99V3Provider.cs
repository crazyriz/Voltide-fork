using System;
using System.Collections.Generic;
using Voltide.Core;
using Voltide.Interop;

namespace Voltide.Providers
{
    public sealed class MchoseK99V3Provider : IDeviceProvider
    {
        private const ushort VendorId = 0x3837;
        private const ushort ProductId = 0x3033;
        private const int ReportLength = 65;
        private const ushort UsagePage = 0x0001;
        private const ushort Usage = 0x0000;
        private readonly object _sync = new object();

        public string Name
        {
            get { return "MCHOSE K99 V3"; }
        }

        public List<DeviceInfo> Discover(List<HidDeviceInfo> catalog)
        {
            List<DeviceInfo> result = new List<DeviceInfo>();
            if (catalog == null) return result;

            foreach (HidDeviceInfo h in catalog)
            {
                if (h == null || h.VendorId != VendorId ||
                    h.ProductId != ProductId || h.UsagePage != UsagePage ||
                    h.Usage != Usage || h.InputReportLength != ReportLength ||
                    h.OutputReportLength != ReportLength ||
                    string.IsNullOrEmpty(h.Path) ||
                    h.Path.IndexOf("mi_01", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                result.Add(new DeviceInfo
                {
                    Id = "3837:3033:MCHOSE_K99_V3",
                    Name = "MCHOSE K99 V3 2.4G",
                    Brand = "MCHOSE",
                    Model = "K99 V3",
                    ShortModel = "K99 V3",
                    Kind = DeviceKind.Keyboard,
                    VendorId = VendorId,
                    ProductId = ProductId,
                    HidPath = h.Path,
                    ProviderName = Name
                });
                break;
            }
            return result;
        }

        public DeviceReading Read(DeviceInfo d)
        {
            if (d == null || string.IsNullOrEmpty(d.HidPath))
                return Offline("HID 路徑無效");

            lock (_sync)
            {
                try
                {
                    using (HidSession session = new HidSession(
                        d.HidPath, ReportLength, ReportLength))
                    {
                        session.Flush(20);
                        byte[] tx = new byte[ReportLength];
                        tx[1] = 0x55;
                        tx[2] = 0x05;
                        tx[4] = 0x38;
                        tx[5] = 0x38;

                        if (!session.Write(tx, 500))
                            return Offline("HID 指令傳送失敗");

                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            byte[] rx = session.Read(700);
                            int percent;
                            bool charging;
                            if (!TryParseResponse(rx, out percent, out charging))
                                continue;

                            return new DeviceReading
                            {
                                Percent = percent,
                                Online = true,
                                Sleeping = false,
                                Charging = charging,
                                UpdatedAt = DateTime.Now,
                                Detail = "2.4G",
                                Raw = BitConverter.ToString(rx).Replace("-", " ")
                            };
                        }
                        return Offline("等待 K99 V3 電量回應逾時");
                    }
                }
                catch (Exception ex)
                {
                    return Offline(ex.Message);
                }
            }
        }

        private static bool TryParseResponse(byte[] rx,
            out int percent, out bool charging)
        {
            percent = 0;
            charging = false;
            // Windows HID includes the leading report ID (0).
            // WebHID payload[40] = funcConfig[32] = Windows rx[41].
            if (rx == null || rx.Length < 42 || rx[0] != 0 ||
                rx[1] != 0xAA || rx[2] != 0x05 ||
                rx[5] != 0x38 || rx[6] != 0 || rx[7] != 0)
                return false;

            byte raw = rx[41];
            int battery = raw & 0x7F;
            if (battery > 100) return false;

            percent = battery;
            charging = (raw & 0x80) != 0;
            return true;
        }

        private static DeviceReading Offline(string error)
        {
            return new DeviceReading
            {
                Percent = -1,
                Online = false,
                Sleeping = false,
                Error = error
            };
        }
    }
}
