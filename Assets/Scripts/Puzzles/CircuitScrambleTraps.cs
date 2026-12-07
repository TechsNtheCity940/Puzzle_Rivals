using UnityEngine;

/// <summary>Tracks genuine decoy routes without powering disconnected wires.</summary>
public sealed class CircuitScrambleTraps
{
    private float surgeBuild, lockRemaining;
    private bool backdraftLatched, surgeLatched;
    public bool IsExploding => lockRemaining>0f;
    public bool RelayActive { get; private set; }

    public void Evaluate(bool a,bool b,bool coreLinked,bool relayPowered,float dt)
    {
        lockRemaining=Mathf.Max(0,lockRemaining-dt);
        RelayActive=relayPowered;
        bool full=a&&b&&coreLinked;
        bool partial=(a^b)&&coreLinked;
        if(!full){surgeBuild=0;surgeLatched=false;}
        if(!partial)backdraftLatched=false;
        if(dt<=0)return;
        if(full&&!surgeLatched)
        {
            surgeBuild+=dt;
            if(surgeBuild>=1.25f)
            {
                lockRemaining=Mathf.Max(lockRemaining,.65f);
                surgeLatched=true;
            }
        }
        if(partial&&!backdraftLatched)
        {
            lockRemaining=Mathf.Max(lockRemaining,.36f);
            backdraftLatched=true;
        }
    }

    public bool IsTrapActive(string name)=>name=="surge"&&(surgeBuild>0 || IsExploding);
}