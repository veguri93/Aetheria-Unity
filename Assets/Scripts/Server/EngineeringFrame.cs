using System;
using System.Globalization;
using System.IO;
using System.Text;

internal sealed class EngineeringFrame
{
    [Flags]
    internal enum Block { None=0, Cooldown=1, Gate=2, Casting=4, MP=8, Control=16, Mode=32, Fear=64 }
    internal struct Row
    {
        internal int Root,Skill,Cost,Ms;
        internal Block Flags;
    }
    internal ushort Type;
    internal int Id,Mp,MaxMp,Next,Skill,Remaining;
    internal long Generation,Request,Action;
    internal string Order,Result;
    internal double Time;
    internal Row[] Rows;
    internal CombatWire.Action Pending;
    static void Require(bool ok)
    {
        if(!ok) throw new InvalidDataException("Invalid engineering packet.");
    }
    static long Number(string s,long min=0,long max=long.MaxValue)
    {
        Require(long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out long value) &&
            value>=min && value<=max && (s.Length==1 || s[0]!='0'));
        return value;
    }
    static int I(string s,int min=0)=>(int)Number(s,min,int.MaxValue);
    internal static EngineeringFrame Decode(ClientPacket p)
    {
        Require(p.Data!=null && p.Data.Length is >0 and <=4096);
        foreach(byte b in p.Data) Require(b>=33 && b<=126);
        var f=Encoding.ASCII.GetString(p.Data).Split('|');
        Require(f[0]=="1");
        var x=new EngineeringFrame{Type=p.Type,Time=p.ReceivedAt};
        switch(p.Type)
        {
            case 152:
                Require(f.Length==6 && OwnedFrame.Order(f[4]) &&
                    f[5] is "accepted" or "unavailable" or "ownership" or "generation" or "unsupported" or "target" or "restricted" or "replay");
                x.Request=Number(f[1],1); x.Id=I(f[2],1); x.Generation=Number(f[3],1);
                x.Order=f[4]; x.Result=f[5];
                break;
            case 153:
                Require(f.Length==10);
                x.Id=I(f[1],1); x.Generation=Number(f[2],1);
                x.Mp=I(f[3]); x.MaxMp=I(f[4]); x.Next=I(f[5]);
                x.Action=Number(f[6]); x.Skill=I(f[7]); x.Remaining=I(f[8]);
                Require(x.Mp<=x.MaxMp && (x.Action==0 ? x.Skill==0 && x.Remaining==0 : x.Skill>0));
                var rows=f[9]==""?Array.Empty<string>():f[9].Split(';');
                Require(rows.Length<=16);
                x.Rows=new Row[rows.Length];
                for(int i=0;i<rows.Length;i++)
                {
                    var r=rows[i].Split(',');
                    Require(r.Length==5);
                    x.Rows[i]=new Row{Root=I(r[0],1),Skill=I(r[1],1),Cost=I(r[2]),Ms=I(r[3]),
                        Flags=(Block)Number(r[4],0,127)};
                }
                break;
            case 154:
                Require(f.Length==3 && f[1]=="clear" || f.Length==9 && f[1]=="pending");
                x.Action=Number(f[2],1);
                if(f.Length==3) break;
                var a=x.Pending=new CombatWire.Action{Id=x.Action,Kind="pending",Source=CombatWire.Key(f[3]),
                    Target=CombatWire.Key(f[4]),Root=I(f[5],1),Skill=I(f[6],1),Duration=I(f[7],1),Received=x.Time};
                a.Elapsed=a.Duration-I(f[8],1);
                Require(a.Elapsed>=0 && a.Source.Kind!="X");
                break;
            default: throw new InvalidDataException("Unexpected engineering packet.");
        }
        return x;
    }
}
