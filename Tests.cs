using System;
using System.Linq;

public class Tests {
    static int checks;
    static void Check(bool ok,string name) {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        checks++;
    }
    static Sensor S(string name,string origin) {
        return new Sensor {Id=origin+"/"+name,Origin=origin,Name=name,Type="Temperature",Value=52};
    }
    public static void Main() {
        var intel=S("CPU Package","Intel Core");
        var amd=S("Core (Tctl/Tdie)","AMD Ryzen");
        var igpu=S("GPU Core","AMD Radeon Graphics");
        var nv=S("GPU","NVIDIA GeForce");
        var rx=S("GPU Core","Radeon RX");
        var arc=S("GPU Core","Intel Arc A");
        Check(SensorPolicy.Pick(new[]{intel}).Single()==intel.Id,"CPU only");
        Check(SensorPolicy.Pick(new[]{igpu,amd,nv}).SequenceEqual(new[]{amd.Id,nv.Id}),"Ryzen plus NVIDIA and integrated GPU");
        Check(SensorPolicy.Pick(new[]{intel,rx}).Last()==rx.Id,"Intel plus Radeon");
        Check(SensorPolicy.Pick(new[]{igpu,arc}).Single()==arc.Id,"Arc priority");
        Check(!SensorPolicy.Pick(new Sensor[0]).Any(),"Empty inventory");
        var other=S("Board","Motherboard");
        Check(SensorPolicy.Pick(new[]{other}).Single()==other.Id,"Unrecognized board");
        var fan=new Sensor{Id="fan",Type="RPM",Value=0};
        Check(SensorPolicy.Pick(new[]{fan}).Single()=="fan","Stopped fan");
        for(int i=0;i<129600;i++)fan.Append(i*2,1000);
        Check(fan.Points.Count<=43200 && fan.Points.Capacity<=43200,"72 hours of samples");
        Check(fan.Range(258298,259198).Count()==451,"Inclusive zoom window");
        Check(!fan.Range(0,4).Any(),"Expired samples");
        Environment.SetEnvironmentVariable("TEMP_MONITOR_PORT","99999");
        Check(SensorPolicy.Port()==48620,"Invalid port");
        Environment.SetEnvironmentVariable("TEMP_MONITOR_PORT","49999");
        Check(SensorPolicy.Port()==49999,"Custom port");
        Console.WriteLine(checks+" tests passed.");
    }
}
