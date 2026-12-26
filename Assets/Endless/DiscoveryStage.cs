using UnityEngine;

public partial class ExpeditionStage
{
    readonly float[] baseIntensity = new float[7];
    readonly Light[] lamps = new Light[8];
    readonly Vector4[] positions = new Vector4[8], energies = new Vector4[8];
    Material sprites, glow;
    Transform discovery, focus;
    Color hue;
    Reward reward;
    float focusHeight;
    readonly Color basalt = new(.16f,.11f,.22f), brass = new(.65f,.37f,.13f);

    Material stone;

    void BuildLights(EndlessData rules)
    {
        stone = rules.propMaterial;
        var shader = Resources.Load<Shader>("DescentLit");
        if (shader && shader.isSupported)
        {
            sprites = new Material(shader);
            sprites.SetFloat("_Ambient", rules.spriteAmbient);
        }
        var emission = Resources.Load<Shader>("RelicGlow");
        if (emission && emission.isSupported) glow = new Material(emission);
        var sun = GameObject.Find("Directional Light");
        if (sun && sun.TryGetComponent<Light>(out var key))
        {
            key.intensity *= .48f;
            key.color = new Color(.73f,.71f,1);
        }
    }

    public void LightSprite(SpriteRenderer art)
    {
        if (sprites && art) art.sharedMaterial = sprites;
    }

    void LateUpdate()
    {
        float time = Time.time;
        if (focus)
        {
            float pulse = Mathf.Sin(time*2.7f);
            focus.localPosition = Vector3.up*(focusHeight+.085f*pulse);
            focus.localRotation = Quaternion.Euler(0,0,pulse*(reward==Reward.Study ? 4 : 1));
            if (reward==Reward.Recruit) focus.localScale = new Vector3(1,1+.12f*Mathf.Sin(time*12),1);
        }
        for(int i=0;i<lamps.Length;i++)
        {
            var lamp=lamps[i];
            if(!lamp || !lamp.isActiveAndEnabled) { energies[i]=Vector4.zero; continue; }
            float t=time+i*4.1f;
            lamp.intensity=(i==7 ? 11 : baseIntensity[i])*(1+.09f*Mathf.Sin(t*5)+.045f*Mathf.Sin(t*12));
            var p=lamp.transform.position;
            positions[i]=new Vector4(p.x,p.y,p.z,1/Mathf.Max(.01f,lamp.range*lamp.range));
            energies[i]=(Vector4)lamp.color*(lamp.intensity*.092f);
        }
        if (!sprites) return;
        sprites.SetVectorArray("_Lamp",positions);
        sprites.SetVectorArray("_Energy",energies);
    }

    Transform Part(Transform parent,string id,Vector3 pos,Vector3 scale,Color tint,
        float angle=0,bool lit=false,PrimitiveType shape=PrimitiveType.Cube)
    {
        var obj=GameObject.CreatePrimitive(shape);
        obj.name=id;
        Destroy(obj.GetComponent<Collider>());
        var tr=obj.transform;
        tr.SetParent(parent,false);
        tr.localPosition=pos;
        tr.localScale=scale;
        tr.localRotation=Quaternion.Euler(0,0,angle);
        var mesh=obj.GetComponent<Renderer>();
        if (lit && glow) mesh.sharedMaterial=glow;
        else if (stone) mesh.sharedMaterial=stone;
        var props=new MaterialPropertyBlock();
        props.SetColor("_BaseColor",tint);
        props.SetColor("_Color",tint);
        props.SetColor("_Glow",tint);
        mesh.SetPropertyBlock(props);
        return tr;
    }

    // shortcut: plain shapes until the sprites exist. Assign Idle and Action in EndlessRun and they are gone.
    public void StandIn(Transform body,Instinct instinct)
    {
        // Sprite space: the feet are 1.28 below the pivot. Enemies face left.
        Transform Add(string id,float x,float y,float w,float h,float d,Color tint,float angle=0,bool lit=false,PrimitiveType shape=PrimitiveType.Cube,float z=0) =>
            Part(body,id,new Vector3(x,y-1.28f,z),new Vector3(w,shape==PrimitiveType.Cylinder ? h*.5f : h,d),tint,angle,lit,shape);
        const PrimitiveType Ball=PrimitiveType.Sphere, Tube=PrimitiveType.Cylinder;
        if (instinct==Instinct.Curse)
        {
            var clay=new Color(.46f,.2f,.15f);
            var ghost=new Color(.45f,1,.62f);
            Add("Foot",0,.08f,.7f,.16f,.7f,basalt,0,false,Tube);
            Add("Belly",0,.82f,1.45f,1.4f,1.2f,clay,0,false,Ball);
            Add("Band",0,.98f,1.47f,.1f,1.22f,brass,0,false,Tube);
            Add("Neck",0,1.55f,.62f,.34f,.62f,clay,0,false,Tube);
            Add("Rim",0,1.75f,.92f,.12f,.92f,brass,0,false,Tube);
            Add("Soul",-.03f,2,.5f,.55f,.4f,ghost,0,true,Ball);
            Add("Wisp",.14f,2.3f,.26f,.34f,.22f,ghost,18,true,Ball);
            for(int side=-1;side<=1;side+=2)
            {
                Add("Handle",side*.72f,1.2f,.13f,.66f,.13f,brass,side*24);
                Add("Eye",-.16f+side*.22f,.82f,.2f,.13f,.1f,ghost,side*-18,true,PrimitiveType.Cube,-.62f);
            }
        }
        else if (instinct==Instinct.Stagger)
        {
            var iron=new Color(.4f,.44f,.52f);
            var dark=new Color(.22f,.23f,.3f);
            var core=new Color(1,.45f,.12f);
            Add("Chest",0,1.35f,1.35f,.95f,.7f,iron);
            Add("Waist",0,.8f,.75f,.3f,.5f,dark);
            Add("Core",-.05f,1.38f,.36f,.36f,.12f,core,45,true,PrimitiveType.Cube,-.38f);
            Add("Head",-.08f,2.05f,.52f,.44f,.46f,iron);
            Add("Visor",-.1f,2.07f,.4f,.1f,.08f,core,0,true,PrimitiveType.Cube,-.26f);
            for(int side=-1;side<=1;side+=2)
            {
                Add("Shoulder",side*.86f,1.68f,.6f,.6f,.62f,dark,0,false,Ball);
                Add("Arm",side*.98f,1.1f,.34f,.75f,.36f,iron,side*6);
                Add("Fist",side*1.02f,.62f,.52f,.46f,.5f,dark);
                Add("Leg",side*.34f,.36f,.42f,.72f,.45f,iron);
                Add("Foot",side*.38f,.08f,.52f,.16f,.62f,dark);
            }
        }
        else
        {
            var robe=new Color(.27f,.09f,.17f);
            var trim=new Color(.72f,.66f,.55f);
            var blight=new Color(.8f,.2f,1);
            Add("Hem",0,.3f,1.2f,.6f,.85f,robe,0,false,Tube);
            Add("Robe",0,.95f,.92f,.9f,.65f,robe,0,false,Tube);
            Add("Stole",-.02f,.95f,.2f,1.15f,.06f,trim,0,false,PrimitiveType.Cube,-.42f);
            Add("Shoulders",0,1.48f,1.12f,.42f,.66f,robe,0,false,Ball);
            Add("Hood",0,1.92f,.64f,.72f,.6f,robe,0,false,Ball);
            Add("Face",-.07f,1.88f,.38f,.44f,.2f,new Color(.05f,.02f,.07f),0,false,Ball,-.25f);
            for(int side=-1;side<=1;side+=2)
                Add("Eye",-.08f+side*.09f,1.92f,.08f,.05f,.05f,blight,0,true,PrimitiveType.Cube,-.38f);
            Add("Staff",-.85f,1.2f,.09f,2.4f,.09f,brass);
            Add("Cross",-.85f,2.35f,.12f,.62f,.12f,blight,0,true);
            Add("Cross",-.85f,2.22f,.44f,.12f,.12f,blight,0,true);
            Add("Sleeve",-.62f,1.3f,.55f,.24f,.3f,robe,-12);
        }
    }

    void Ring(string id,float y,float width,float height,Color color,bool lit=false)
    {
        Part(discovery,id,new Vector3(0,y,0),new Vector3(width,height*.5f,width),color,0,lit,PrimitiveType.Cylinder);
    }

    public void ShowDiscovery(Discovery entry,CharacterData guest)
    {
        ClearDiscovery();
        Sfx.Play(Cue.Event);
        discovery=new GameObject(entry.name).transform;
        var front=GetComponent<CombatManager>().PartySlot(0);
        discovery.position=new Vector3(2.65f,front.y-1.27f,front.z);
        hue=entry.lightColor;
        reward=entry.reward;
        var beacon=new GameObject("Event light").AddComponent<Light>();
        beacon.transform.SetParent(discovery,false);
        beacon.transform.localPosition=new Vector3(-.72f,1.65f,-.9f);
        beacon.range=7;
        beacon.color=hue;
        lamps[7]=beacon;
        if (guest)
        {
            var visitor=new GameObject(guest.characterName).AddComponent<SpriteRenderer>();
            visitor.transform.SetParent(discovery,false);
            var battle=GetComponent<CombatManager>();
            float scale=battle.heroScale;
            visitor.transform.localScale=Vector3.one*scale;
            visitor.transform.localPosition=new Vector3(2.4f,1.27f+battle.HeroOffset(guest.characterSprite,scale),0);
            visitor.sprite=guest.characterSprite;
            visitor.flipX=true;
            LightSprite(visitor);
        }
        if (entry.prop)
        {
            var custom=Instantiate(entry.prop,discovery,false);
            foreach(var art in custom.GetComponentsInChildren<SpriteRenderer>()) LightSprite(art);
            return;
        }
        focus=new GameObject("Living sigil").transform;
        focus.SetParent(discovery,false);
        if(reward==Reward.Heal)
        {
            Ring("Steps",.1f,2.45f,.2f,basalt);
            Ring("Well",.51f,1.91f,.76f,basalt);
            Ring("Gilt",.83f,2.07f,.09f,brass);
            Ring("Basin",.96f,2.22f,.19f,basalt);
            Ring("Spring",1.07f,1.94f,.065f,hue,true);
            for(int i=-2;i<=2;i++)
                Part(discovery,"Inlay",new Vector3(i*.34f,.5f,-.96f+.063f*i*i),new Vector3(.13f,.27f,.085f),hue,0,true);
            focusHeight=2.12f;
            Part(focus,"Restore",Vector3.zero,new Vector3(1.1f,.33f,.21f),hue,0,true);
            Part(focus,"Restore",Vector3.zero,new Vector3(.33f,1.1f,.21f),hue,0,true);
        }
        else if(reward==Reward.Study)
        {
            Ring("Plinth",.11f,1.85f,.22f,basalt);
            Ring("Lectern",.63f,.8f,.95f,basalt);
            Ring("Band",.88f,.86f,.09f,hue,true);
            Ring("Desk",1.15f,1.42f,.2f,brass);
            focusHeight=2.14f;
            for(int side=-1;side<=1;side+=2)
            {
                var cover=Part(focus,"Binding",new Vector3(side*.59f,0,0),new Vector3(1.22f,1.26f,.15f),hue,side*13,true);
                Part(cover,"Vellum",new Vector3(0,0,-.6f),new Vector3(.88f,.87f,.28f),new Color(1,.83f,.61f),0,true);
                for(int i=0;i<4;i++)
                    Part(cover,"Script",new Vector3(0,.23f-i*.15f,-.8f),new Vector3(i==3 ? .34f : .61f,.042f,.1f),basalt,0,true);
            }
            Part(focus,"Bookmark",new Vector3(.14f,-.59f,-.21f),new Vector3(.14f,.65f,.06f),hue,0,true);
        }
        else if(reward==Reward.Bless)
        {
            var stone=new Color(.4f,.39f,.47f);
            Ring("Plinth",.13f,1.9f,.26f,basalt);
            Ring("Gilt",.29f,1.62f,.07f,brass);
            Ring("Robe",.95f,.95f,1.25f,stone);
            Ring("Sash",1.12f,1,.09f,hue,true);
            Part(discovery,"Shoulders",new Vector3(0,1.62f,0),new Vector3(1.1f,.4f,.62f),stone,0,false,PrimitiveType.Sphere);
            Part(discovery,"Head",new Vector3(0,2.02f,0),Vector3.one*.5f,stone,0,false,PrimitiveType.Sphere);
            Part(discovery,"Hands",new Vector3(0,1.42f,-.48f),new Vector3(.2f,.42f,.2f),stone,45);
            for(int side=-1;side<=1;side+=2)
                for(int i=0;i<3;i++)
                    Part(discovery,"Feather",new Vector3(side*(.72f+i*.2f),1.72f-i*.2f,.2f),new Vector3(.2f,1.25f-i*.22f,.08f),stone,-side*(24+i*15));
            focusHeight=2.52f;
            for(int i=0;i<12;i++)
            {
                float turn=i*Mathf.PI/6;
                Part(focus,"Halo",new Vector3(Mathf.Cos(turn)*.48f,Mathf.Sin(turn)*.13f,0),new Vector3(.2f,.07f,.07f),hue,i*30+90,true);
            }
        }
        else
        {
            Ring("Hearth",.08f,2,.16f,basalt);
            focusHeight=.86f;
            for(int side=-1;side<=1;side+=2)
            {
                Part(discovery,"Log",new Vector3(0,.35f,-.34f),new Vector3(1.81f,.25f,.35f),brass,side*18);
                Part(focus,"Flame",new Vector3(side*.32f,0,0),new Vector3(.53f,.83f,.44f),hue,side*34,true);
            }
            Part(focus,"Ember",new Vector3(0,.31f,0),new Vector3(.55f,1.17f,.48f),hue,19,true);
            Part(focus,"Heart",new Vector3(0,-.05f,-.35f),new Vector3(.38f,.62f,.15f),new Color(1,.86f,.42f),-18,true);
            Part(discovery,"Join",new Vector3(2.4f,3,0),new Vector3(.62f,.16f,.12f),hue,0,true);
            Part(discovery,"Join",new Vector3(2.4f,3,0),new Vector3(.16f,.62f,.12f),hue,0,true);
        }
        focus.localPosition=Vector3.up*focusHeight;
    }

    public void ClearDiscovery()
    {
        if(discovery) Destroy(discovery.gameObject);
        discovery=focus=null;
        lamps[7]=null;
        energies[7]=Vector4.zero;
    }

    void DisposeLights()
    {
        ClearDiscovery();
        if(sprites) Destroy(sprites);
        if(glow) Destroy(glow);
    }
}
