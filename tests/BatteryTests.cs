using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
namespace MouseBatteryTray
{
    // Offline by default. Only --probe performs the model and battery queries.
    internal static class BatteryTests
    {
        static int passed;
        static void Check(string label, bool ok)
        {
            if (!ok) throw new Exception(label);
            Console.WriteLine("PASS " + label);
            ++passed;
        }
        static Endpoint Port(bool cable)
        {
            return new Endpoint { Cable=cable, UsagePage=0xFF00, Input=20, Output=20 };
        }
        static bool Unknown(Reading r)
        {
            return !r.Valid && r.Level=="--" && !r.Charging && r.Link=="未知" &&
                r.Charge=="未知" && new Settings().Observe(r)==0;
        }
        static Reading Failure(Exception error)
        {
            return Battery.ReadFrom(new List<Endpoint>{ Port(false) }, delegate { throw error; });
        }
        static int Probe()
        {
            try
            {
                Reading r=Battery.Read();
                if (!r.Valid)
                {
                    if (!Unknown(r)) throw new InvalidDataException("Invalid empty state");
                    Console.WriteLine("UNKNOWN " + r.Reason + " | alert suppressed");
                    return 2;
                }
                Console.WriteLine(r.Cable ? "VALID cable" : "VALID receiver");
                return 0;
            }
            catch (Exception e)
            {
                // Do not print hardware identifiers, paths or exception messages.
                Console.WriteLine("UNKNOWN "+e.GetType().Name);
                return 2;
            }
        }
        static bool Rejects(byte[] b)
        {
            try { Battery.ValidateIdentity(b,1,2); return false; }
            catch (InvalidDataException) { return true; }
        }
        static int FilterTests()
        {
            Check("default-products",DeviceFilter.Resolve(null,DeviceFilter.DefaultVendor,false)>0 &&
                DeviceFilter.Resolve("",DeviceFilter.DefaultMouse,false)==DeviceFilter.DefaultMouse &&
                DeviceFilter.Resolve(null,DeviceFilter.DefaultReceiver,true)==DeviceFilter.DefaultReceiver);
            Check("overrides",DeviceFilter.Resolve("000A",1,false)==10 &&
                DeviceFilter.Resolve("off",1,true)==0 && DeviceFilter.Resolve("off",1,false)<0 &&
                DeviceFilter.Resolve("broken",1,true)<0);
            byte[] model=new byte[16];
            model[6]=12; model[8]=2; model[10]=1;
            Battery.ValidateIdentity(model,1,2);
            model[8]=3;
            Check("wrong-wireless-model",Rejects(model));
            model[8]=2; model[10]=3;
            Check("wrong-usb-or-truncated", Rejects(model) && Rejects(new byte[8]));
            Console.WriteLine("PASS filters="+passed);
            return 0;
        }
        static int AlertTests()
        {
            Settings s=new Settings();
            Reading low=new Reading { Percent=20, State=0 };
            Check("first-low", s.Observe(low,false)==20);
            Check("suppress-duplicate-and-disconnect", s.Observe(low,false)==0 &&
                s.Observe(Reading.AfterChange(low,true),false)==0 && s.Observe(low,false)==0);
            Check("ten-then-five", s.Observe(new Reading{Percent=10, State=0},false)==10 &&
                s.Observe(new Reading{Percent=5, State=0},false)==5);
            Check("charging-rearms", s.Observe(new Reading{Percent=50, State=1},false)==0 &&
                s.Observe(low,false)==20);
            Check("disabled-alerts", new Settings{Alerts=false}.Observe(low,false)==0);
            Check("resume-fresh-result-only", !Reading.AcceptResult(1,2,false) &&
                !Reading.AcceptResult(2,2,true) && Reading.AcceptResult(2,2,false));
            Console.WriteLine("PASS alerts="+passed);
            return 0;
        }
        public static int Main(string[] args)
        {
            if (args.Length==1 && args[0]=="--probe") return Probe();
            if (args.Length==1 && args[0]=="--filters") return FilterTests();
            if (args.Length==1 && args[0]=="--alerts") return AlertTests();
            if (args.Length!=0) return 1;
            Check("no-device", Unknown(Battery.ReadFrom(new List<Endpoint>(),delegate { throw new Exception(); })));
            Check("timeout", Unknown(Failure(new TimeoutException())));
            Check("io-failure", Unknown(Failure(new IOException())));
            Check("access-denied", Unknown(Failure(new Win32Exception(5))));
            Check("invalid-model", Unknown(Failure(new InvalidDataException())));
            Reading valid=Battery.Decode(new byte[]{61,0,1,0},true);
            Check("valid-charge",valid.Valid && valid.Charging && valid.Level=="61%");
            Check("disconnect-clears-old-value",Unknown(Reading.AfterChange(valid,true)));
            Check("late-response-ignored",!Reading.AcceptResult(1,2,false));
            Check("sleep-suppresses-results",!Reading.AcceptResult(2,2,true));
            Check("reconnect",Reading.AcceptResult(2,2,false));
            Check("zero-valid",Battery.Decode(new byte[4],false).Level=="0%");
            Check("full-valid",Battery.Decode(new byte[]{100,0,3,0},false).Level=="100%");
            foreach (byte[] invalid in new byte[][] { new byte[2], new byte[]{101,0,0,0} })
            {
                Reading bad=Battery.ReadFrom(new List<Endpoint>{Port(false)},delegate {return Battery.Decode(invalid,false);});
                Check(invalid.Length==2 ? "short-reply" : "over-100", Unknown(bad));
            }
            Check("cable-first",Battery.ReadFrom(new List<Endpoint>{Port(false),Port(true)},
                delegate(Endpoint p,byte slot){return Battery.Decode(new byte[4],p.Cable);}).Cable);
            Check("unconfigured-filter",DeviceFilter.Number(null)<0 && DeviceFilter.Number("path")<0 &&
                DeviceFilter.Number("0000")<0 && DeviceFilter.Number("0001")==1);
            Console.WriteLine("PASS total="+passed);
            return 0;
        }
    }
}
