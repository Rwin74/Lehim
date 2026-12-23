using System;
using System.Collections.Generic;
using System.Linq;

namespace Lehim
{
    /// <summary>Ekran görüntüsü ve arayüz denemesi için örnek bilgisayar. Yalnızca DENEME derlemesinde vardır.</summary>
    static class Demo
    {
        public static FakePlatform Create()
        {
            string kind = Environment.GetEnvironmentVariable("LEHIM_DENEME") ?? "karisik";
            FakePlatform p = new FakePlatform { Speed = 900 };
            DateTime a = new DateTime(2024, 3, 12), b = new DateTime(2025, 9, 2), old = new DateTime(2006, 6, 21);
            Func<string, string, string, int, string, string, string, DateTime?, string, Device> d = (id, n, c, code, v, pr, inf, dt, hw) => FakePlatform.Dev(id, n, c, code, v, pr, inf, dt, hw.Split('|'));
            p.Devices.Add(d("PCI\\1", "NVIDIA GeForce RTX 4060 Laptop GPU", "Display", 0, "32.0.16.1714", "NVIDIA", "oem12.inf", b, "PCI\\VEN_10DE&DEV_28E0"));
            p.Devices.Add(d("PCI\\2", "Intel(R) UHD Graphics", "Display", 0, "31.0.101.5590", "Intel Corporation", "oem13.inf", a, "PCI\\VEN_8086&DEV_A788"));
            p.Devices.Add(d("HDA\\1", "Realtek(R) Audio", "MEDIA", 0, "6.0.9600.1", "Realtek Semiconductor Corp.", "oem3.inf", a, "HDAUDIO\\FUNC_01&VEN_10EC&DEV_0256"));
            p.Devices.Add(d("ROOT\\NET\\0000", "Demo VPN Adapter", "Net", 0, "1.0.0.1", "Demo", "oem2.inf", a, "ORNEKVPN"));
            p.Devices.Add(d("PCI\\3", "Intel(R) Wi-Fi 6 AX201 160MHz", "Net", 0, "22.250.1.2", "Intel", "oem4.inf", a, "PCI\\VEN_8086&DEV_51F0"));
            p.Devices.Add(d("PCI\\4", "Realtek PCIe GbE Family Controller", "Net", 0, "10.68.815.2023", "Realtek", "oem8.inf", a, "PCI\\VEN_10EC&DEV_8168"));
            p.Devices.Add(d("USB\\1", "Intel(R) Wireless Bluetooth(R)", "Bluetooth", 0, "22.250.0.4", "Intel Corporation", "oem5.inf", a, "USB\\VID_8087&PID_0026"));
            p.Devices.Add(d("PCI\\5", "Standard NVM Express Controller", "SCSIAdapter", 0, "10.0.26100.1", "Microsoft", "stornvme.inf", old, "PCI\\VEN_144D&DEV_A80A"));
            p.Devices.Add(d("SCSI\\1", "Demo NVMe 512 GB", "DiskDrive", 0, "10.0.26100.1", "Microsoft", "disk.inf", old, "SCSI\\DISK"));
            for (int i = 0; i < 8; i++) p.Devices.Add(d("CPU\\" + i, "Demo CPU 8-Core", "Processor", 0, "10.0.26100.1", "Microsoft", "cpu.inf", old, "ACPI\\GENUINEINTEL"));
            foreach (string n in new[] { "PCI Express Root Complex", "High precision event timer", "System timer", "ACPI Fan", "ACPI Lid", "Programmable interrupt controller" }) p.Devices.Add(d("SYS\\" + n, n, "System", 0, "10.0.26100.1", "Microsoft", "machine.inf", old, "ACPI\\PNP0A08"));
            foreach (string n in new[] { "USB Root Hub (USB 3.0)", "Generic USB Hub", "USB Composite Device" }) p.Devices.Add(d("U\\" + n, n, "USB", 0, "10.0.26100.1", "Microsoft", "usbhub3.inf", old, "USB\\ROOT_HUB30"));
            p.Devices.Add(d("HID\\1", "HID Keyboard Device", "Keyboard", 0, "10.0.26100.1", "Microsoft", "keyboard.inf", old, "HID\\X"));
            p.Devices.Add(d("HID\\2", "HID-compliant mouse", "Mouse", 0, "10.0.26100.1", "Microsoft", "msmouse.inf", old, "HID\\Y"));
            p.Devices.Add(d("CAM\\1", "Integrated Camera", "Camera", 0, "10.0.26100.1", "Microsoft", "usbvideo.inf", old, "USB\\VID_13D3&PID_56A2"));
            p.Maker = "LENOVO";
            p.Monitors.Add(new MonitorInfo { Code = "BOE", Internal = true, Width = 1920, Height = 1080, Hz = 60, MaxHz = 144 });
            p.Monitors.Add(new MonitorInfo { Code = "GSM", Name = "LG ULTRAGEAR", Width = 2560, Height = 1440, Hz = 144, MaxHz = 144 });
            p.StartMenu["Lenovo Vantage"] = "demo!App";
            if (kind != "temiz")
            {
                p.Devices.Add(d("PCI\\6", Categories.DescribeUnknown("", new[] { "PCI\\VEN_8086&DEV_51A3&CC_0C05" }), "", 28, "", "", "", null, "PCI\\VEN_8086&DEV_51A3|PCI\\VEN_8086&CC_0C05"));
                p.Devices.Add(d("USB\\2", "Goodix Fingerprint Reader", "Biometric", 10, "3.0.61.250", "Goodix", "oem9.inf", a, "USB\\VID_27C6&PID_639C"));
                Func<string, string, string, string, string, string, DateTime, long, Candidate> u = (k, cls, prov, model, hw, v, dt, sz) => new Candidate { Key = k, DriverClass = cls, Provider = prov, Model = model, Title = prov + " - " + cls + " - " + v, HardwareId = hw, Version = v, DriverDate = dt, PublishedAt = dt, Size = sz };
                p.Updates.Add(u("w1", "System", "INTEL", "SMBus - 51A3", "PCI\\VEN_8086&DEV_51A3", "10.1.36.7", new DateTime(2025, 4, 2), 340000));
                p.Updates.Add(u("w2", "Net", "Intel", "Intel(R) Wi-Fi 6 AX201 160MHz", "PCI\\VEN_8086&DEV_51F0", "23.160.0.4", new DateTime(2026, 9, 14), 31000000));
                p.Updates.Add(u("w3", "Bluetooth", "Intel Corporation", "Intel(R) Wireless Bluetooth(R)", "USB\\VID_8087&PID_0026", "23.160.0.8", DateTime.Now.AddDays(-4), 4100000));
                p.Updates.Add(u("w4", "MEDIA", "Realtek", "Realtek(R) Audio", "HDAUDIO\\FUNC_01&VEN_10EC&DEV_0256", "6.0.9500.1", new DateTime(2023, 6, 1), 120000000));
                p.Updates.Add(u("w6", "Extension", "Intel", "Intel(R) UHD Graphics", "PCI\\VEN_8086&DEV_A788", "31.0.101.5600", new DateTime(2026, 9, 1), 900000));
                p.Updates.Add(u("w5", "Firmware", "Demo", "System Firmware", "UEFI\\RES_X", "1.0.0.12", new DateTime(2026, 2, 1), 18000000));
                p.Nvidia.Add(new NvidiaRelease { Version = "621.40", Name = "GeForce Game Ready Driver", Whql = true, Released = new DateTime(2026, 11, 24), SizeText = "1.04 GB", Url = "https://us.download.nvidia.com/x.exe", Products = new List<string> { "GeForce RTX 4060 Laptop GPU" } });
                p.CuredByRestart.Add("USB\\2");
                foreach (Device old0 in p.Devices.Where(x => x.IsVendorDriver).ToList())
                {
                    string id = old0.InstanceId, inf = old0.InfName, ver = old0.DriverVersion;
                    p.OnAdd[inf] = x => { if (x.InstanceId == id) { x.ProblemCode = 0; x.InfName = inf; x.DriverVersion = ver; } };
                }
                if (kind == "geri")
                {
                    p.BreaksDevice.Add("w2"); p.FailsInstall.Add("nv:621.40"); p.CuredByRestart.Clear();
                    p.OnAdd["oem4.inf"] = x => { if (x.InstanceId == "PCI\\3") { x.ProblemCode = 0; x.InfName = "oem4.inf"; x.DriverVersion = "22.250.1.2"; } };
                }
                if (kind == "cevrimdisi") p.Internet = false;
            }
            if (kind == "ayar") { p.Excluded = true; p.Hidden = p.Updates; p.Updates = new List<Candidate>(); p.Nvidia.Clear(); foreach (Device x in p.Devices) x.ProblemCode = 0; }
            return p;
        }
    }
}
