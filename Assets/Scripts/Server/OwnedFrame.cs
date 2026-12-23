using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Packet 134 is an ASCII subset of UTF-8. It contains no client-defined names or flags.
internal sealed class OwnedFrame
{
    internal string Event,Kind,Mode,Reason;
    internal int Id,Owner,Template,Model,Hp,MaxHp,Mp,MaxMp,Skill,TargetKind,TargetId,Windup;
    internal long Generation,Remaining;
    internal bool Destructible;
    internal Vector3 Position;
    internal float Yaw;
    internal double Received;
    internal bool Mobile=>MobileKind(Kind);
    internal static bool MobileKind(string kind)=>kind is "Creature" or "Spirit" or "Companion" or "Guardian" or "Support";
    internal static bool Order(string command)=>command is "Follow" or "Stay" or "Attack" or "Assist" or
        "Defend" or "Passive" or "Return" or "Dismiss";

    static void Require(bool ok)
    {
        if(!ok) throw new InvalidDataException("Invalid owned entity event.");
    }
    internal static OwnedFrame Decode(ClientPacket packet)
    {
        Require(packet.Type==134 && packet.Data!=null && packet.Data.Length is >0 and <=65533);
        foreach(byte b in packet.Data) Require(b>=33 && b<=126);
        var f=Encoding.ASCII.GetString(packet.Data).Split('|');
        Require(f.Length>=4 && f[0]=="1");
        var culture=CultureInfo.InvariantCulture;
        int Number(int i,int min=1)
        {
            Require(int.TryParse(f[i],NumberStyles.None,culture,out int n) && n>=min);
            return n;
        }
        float Coordinate(int i)
        {
            Require(float.TryParse(f[i],NumberStyles.Float,culture,out float n) && float.IsFinite(n));
            return n;
        }
        Require(long.TryParse(f[3],NumberStyles.None,culture,out long generation) && generation>0);
        var a=new OwnedFrame{Event=f[1],Id=Number(2),Generation=generation,Received=packet.ReceivedAt};
        switch(a.Event)
        {
            case "spawn":
            case "state":
                bool spawn=a.Event=="spawn";
                Require(f.Length==(spawn?19:13));
                int i=spawn?8:4;
                a.Position=new Vector3(Coordinate(i),Coordinate(i+1),Coordinate(i+2));
                a.Yaw=Coordinate(i+3);
                a.Hp=Number(i+4,0);a.MaxHp=Number(i+5);
                a.Mp=Number(i+6,0);a.MaxMp=Number(i+7,0);
                Require(a.Hp<=a.MaxHp && a.Mp<=a.MaxMp);
                a.Mode=f[spawn?17:12];
                Require(Order(a.Mode) && a.Mode!="Dismiss");
                if(spawn)
                {
                    a.Owner=Number(4);a.Template=Number(5);a.Kind=f[6];a.Model=Number(7);
                    Require(a.Mobile || a.Kind is "Turret" or "Ward" or "Healer" or "Rune" or "Device" or "Trap");
                    Require(a.Mobile || a.Mode=="Assist");
                    a.Remaining=Number(16,0);
                    Require(a.Remaining<=86400000 && f[18] is "0" or "1");
                    a.Destructible=f[18]=="1";
                }
                break;
            case "cast": case "hit": case "trigger":
                Require(f.Length==8);
                a.Skill=Number(4);a.TargetKind=Number(5,0);a.TargetId=Number(6);a.Windup=Number(7,0);
                Require(a.TargetKind is 0 or 1 or 3 && (a.Event=="cast" || a.Windup==0));
                break;
            case "end":
                Require(f.Length==5 && f[4] is "Owner" or "Dismiss" or "Death" or "Replace" or "Expired" or
                    "Leash" or "Spent" or "Shutdown" or "Fault");
                a.Reason=f[4];
                break;
            default: throw new InvalidDataException("Unknown unit event.");
        }
        return a;
    }
}
