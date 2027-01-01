using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed class ProjectileFrame
{
    internal long Id;
    internal CombatWire.Actor Source, Target;
    internal int Root, Skill, Lifetime;
    internal Vector3 Origin, Aim;
    internal float Speed;
    internal bool Tracking;
    internal string Key, Reason;
    internal double Received;
    internal bool Launch => Key!=null;

    static void Require(bool valid)
    {
        if(!valid) throw new InvalidDataException("Invalid projectile presentation v1.");
    }
    static int Positive(string s)
    {
        Require(int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var i) && i>0);
        return i;
    }
    static float Number(string s)
    {
        Require(float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var n) && float.IsFinite(n));
        return n;
    }
    internal static ProjectileFrame Parse(ClientPacket p)
    {
        Require(p.Type==158 && p.Data is {Length:>0 and <=512});
        foreach(byte b in p.Data) Require(b>=33 && b<=126);
        var f=Encoding.ASCII.GetString(p.Data).Split('|');
        Require(f.Length>=4 && f[0]=="1");
        var value=new ProjectileFrame{Received=p.ReceivedAt};
        Require(long.TryParse(f[2],NumberStyles.None,CultureInfo.InvariantCulture,out value.Id) && value.Id>0);
        if(f[1]=="end")
        {
            if(f[3]=="impact") Require(f.Length==4);
            else
            {
                Require(f.Length==5 && f[3]=="cancel" && f[4] is "invalid" or "expired" or "evaded" or "shutdown" or "fault");
                value.Reason=f[4];
            }
            return value;
        }
        Require(f.Length==17 && f[1]=="launch");
        value.Source=CombatWire.Key(f[3]);
        value.Target=CombatWire.Key(f[4]);
        Require(value.Source.Kind=="P" && value.Target.Kind!="X" && value.Source.Key!=value.Target.Key);
        value.Root=Positive(f[5]);
        value.Skill=Positive(f[6]);
        value.Origin=new Vector3(Number(f[7]),Number(f[8]),Number(f[9]));
        value.Aim=new Vector3(Number(f[10]),Number(f[11]),Number(f[12]));
        value.Speed=Number(f[13]);
        value.Lifetime=Positive(f[14]);
        Require(value.Speed is >=.1f and <=1000 && value.Lifetime<=10000 && f[15] is "0" or "1");
        value.Tracking=f[15]=="1";
        value.Key=f[16];
        Require(value.Key.Length is >0 and <=128);
        for(int i=0;i<value.Key.Length;i++)
        {
            char c=value.Key[i];
            Require(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' || i>0 && c is '-' or '_');
        }
        return value;
    }
}
