using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;

namespace MouseBatteryTray
{
    internal sealed class Reading
    {
        internal const string DeviceName = "Logitech PRO X SUPERLIGHT 2";
        internal int Percent = -1, State = -1, External = -1;
        internal bool Cable;
        internal DateTime Stamp = DateTime.Now;
        internal string Reason;
        internal bool Valid { get { return Percent >= 0 && Percent <= 100; } }
        internal bool Charging { get { return State == 1 || State == 2; } }
        internal string Level { get { return Valid ? Percent + "%" : "--"; } }
        internal string Link { get { return Valid ? (Cable ? "USB 有线" : "LIGHTSPEED") : "未知"; } }
        internal string Charge
        {
            get
            {
                switch(State)
                {
                    case 0: return "未充电";
                    case 1: return "正在充电";
                    case 2: return "慢速充电";
                    case 3: return "已充满";
                    case 4: return "充电异常";
                    default: return "未知";
                }
            }
        }
        internal string Tooltip
        {
            get
            {
                return DeviceName + "\n剩余电量：" + Level + (Valid ? "" : "（" + Reason + "）") +
                    "\n连接方式：" + Link + "\n充电状态：" + Charge +
                    (Valid ? "\n最后更新：" : "\n检查时间：") + Stamp.ToString("HH:mm:ss");
            }
        }
        internal static Reading AfterChange(Reading previous, bool removed)
        {
            return removed ? Missing("连接已变化") : previous;
        }
        internal static bool AcceptResult(int started, int now, bool paused)
        {
            return !paused && started == now;
        }
        internal static Reading Missing(string why) { return new Reading { Reason=why }; }
    }

    internal static class Battery
    {
        // Re-resolve feature indexes on every connection. The receiver PID alone
        // does not identify the paired mouse. 0x0003 returns the transport IDs.
        static void CheckIdentity(HidChannel link)
        {
            byte ident = link.Lookup(0x0003)[0];
            if (ident == 0) throw new InvalidDataException("No identity feature");
            ValidateIdentity(link.Ask(ident, 0), DeviceFilter.Mouse, DeviceFilter.Wireless);
        }

        internal static void ValidateIdentity(byte[] model, int expectedUsb, int expectedWireless)
        {
            if (model == null || model.Length < 13) throw new InvalidDataException("Truncated model record");
            int bits = model[6], pos = 7;
            int usb=0, wireless=0;
            for (int bit=1;bit<=8;bit*=2)
            {
                if ((bits & bit) == 0) continue;
                if (pos >= 13) throw new InvalidDataException("Invalid model record");
                int id = (model[pos]<<8) | model[pos+1];
                pos += 2;
                if (bit == 4) wireless=id;
                if (bit == 8) usb=id;
            }
            if (usb != expectedUsb || (wireless != 0 && wireless != expectedWireless))
                throw new InvalidDataException("Different mouse model");
        }

        static Reading Query(Endpoint ep, byte slot)
        {
            using (HidChannel link=new HidChannel(ep,slot))
            {
                CheckIdentity(link);
                byte feature = link.Lookup(0x1004)[0];
                if (feature == 0) throw new InvalidDataException("No unified battery");
                byte[] capabilities=link.Ask(feature,0);
                // Bit 1 is State of Charge. Level bits are deliberately never converted to percentages.
                if ((capabilities[1] & 2) == 0) throw new InvalidDataException("No state-of-charge support");
                byte[] status=link.Ask(feature,1);
                return Decode(status, ep.Cable);
            }
        }

        internal static Reading Decode(byte[] status, bool cable)
        {
            if (status == null || status.Length < 4 || status[0] > 100)
                throw new InvalidDataException("Invalid charge percentage");
            return new Reading { Percent=status[0], State=status[2], External=status[3], Cable=cable };
        }

        internal static Reading Read()
        {
            if (!DeviceFilter.Ready) return Reading.Missing("设备配置无效");
            return ReadFrom(Discovery.List(), Query);
        }

        internal static Reading ReadFrom(List<Endpoint> ports, Func<Endpoint,byte,Reading> query)
        {
            // A cable plugged into the PC takes precedence over an idle receiver.
            ports.Sort(delegate(Endpoint a,Endpoint b) { return b.Cable.CompareTo(a.Cable); });
            string why="未连接";
            foreach (Endpoint ep in ports)
            {
                if (!ep.LongReports) continue;
                byte[] slots = ep.Cable ? new byte[]{255,1} : new byte[]{1};
                foreach (byte slot in slots)
                {
                    try { return query(ep,slot); }
                    catch(TimeoutException) { why="离线或休眠"; }
                    catch(InvalidDataException ex) { why="无法确认电量"; Log.Once(ex.Message); break; }
                    catch(Win32Exception ex)
                    {
                        why=ex.NativeErrorCode==5 ? "访问受限" : "设备不可用";
                        if(ex.NativeErrorCode==5) Log.Once("HID access denied");
                        break;
                    }
                    catch(IOException) { why="设备无响应"; }
                }
            }
            return Reading.Missing(why);
        }
    }
}
