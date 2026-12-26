using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public partial class CombatManager
{
    [Header("Combat cut-ins")]
    [Range(0,1)] public float impactMotion = 1;
    [SerializeField] RectTransform cutInAnchor;
    [SerializeField] Vector2 portraitOffset = new(-412, 0);
    [SerializeField] Vector2 nameplateOffset = new(355, 0);
    (SkillData skill,bool last,bool critical) cinematic;
    GameObject film;
    Camera impactCamera;
    Vector3 cameraHome;

    void ClearCinema()
    {
        if (film) Destroy(film);
        film=null;
        if (impactCamera) impactCamera.transform.position = cameraHome;
        impactCamera = null;
    }

    RectTransform Overlay(string id,int order)
    {
        var root = new GameObject(id,typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder=order;
        var scaler=root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1600,900);
        scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        return (RectTransform)root.transform;
    }

    IEnumerator AnnounceTactic(string code, CombatUnitView target) =>
        Announce(code + "   /   " + GrandmasterTactics.Name(code),target,Gold);

    IEnumerator Announce(string text, CombatUnitView target, Color color, int size = 30, Vector3 offset = default)
    {
        var label = Popup(text,360,56,size,color);
        label.raycastTarget = false;
        // Starts at the health bar, which already follows the head of every sprite.
        var start = Camera.main.WorldToScreenPoint(target.transform.position + Vector3.up*target.LabelHeight + offset);
        float scale = hud.lossyScale.y;
        float inset = Mathf.Min((size < 30 ? 90 : 204) * scale, Screen.width * .5f);
        start.x = Mathf.Clamp(start.x,inset,Screen.width-inset);
        const float duration = .7f;
        for (float t=0;t<duration;t+=Mathf.Max(Time.unscaledDeltaTime,Time.deltaTime))
        {
            float p = t/duration;
            var point = start;
            point.y = Mathf.Clamp(start.y + (36 + 42*p*(2-p))*scale,32*scale,Screen.height-32*scale);
            label.transform.position = point;
            label.transform.localScale = Vector3.one*(1 + .12f*impactMotion*Mathf.Sin(Mathf.PI*Mathf.Min(1,p*3)));
            label.canvasRenderer.SetAlpha(1-Mathf.SmoothStep(0,1,(p-.75f)*4));
            yield return null;
        }
        Destroy(label.gameObject);
    }

    IEnumerator PlayCutIn(CharacterData hero,SkillData skill,bool last,bool critical)
    {
        Sfx.Play(last ? Cue.LastStand : Cue.Critical);
        var root=Overlay("Eclipse",90);
        film=root.gameObject;
        var shade=Box(root,"Blackout",0,0,10000,10000,Color.clear);
        shade.raycastTarget=true;
        var accent=last ? new Color(.35f,.96f,1) : new Color(1,.8f,.27f);
        var ink=last ? new Color(.33f,.024f,.72f) : new Color(.75f,.045f,.105f);
        float height=last ? 406 : 304;
        var slash=Box(root,"Slash",0,0,6500,height+24,accent).rectTransform;
        slash.localRotation=Quaternion.Euler(0,0,last ? 6 : -5);
        var strip=Box(slash,"Ink",0,0,6500,height,ink);
        strip.gameObject.AddComponent<Mask>().showMaskGraphic=true;
        var stage=strip.transform;
        Box(stage,"Shadow",0,-24,6500,height*.8f,new Color(.055f,.019f,.115f));
        var streaks=new RectTransform[26];
        for(int i=0;i<streaks.Length;i++)
        {
            var tint=i%3==0 ? accent : ink;
            tint.a=.65f;
            streaks[i]=Box(stage,"Streak",0,0,90+i*53%480,2+i%6,tint).rectTransform;
        }
        RectTransform Portrait(float x,Color tint)
        {
            var art=Node<RawImage>(stage,"Portrait",x,-56,760,760);
            art.color=tint;
            if(hero.selectionPortrait)
            {
                art.texture=hero.selectionPortrait;
                art.uvRect=hero.portraitUV;
            }
            else if(hero.DisplaySprite)
            {
                var sprite=hero.DisplaySprite;
                var rect=sprite.rect;
                var tex=sprite.texture;
                art.texture=tex;
                art.uvRect=new Rect(rect.x/tex.width,rect.y/tex.height,rect.width/tex.width,rect.height/tex.height);
            }
            else art.enabled=false;
            if (art.texture)
            {
                float ratio=art.texture.height*art.uvRect.height/(art.texture.width*art.uvRect.width);
                art.rectTransform.sizeDelta=new Vector2(760,760*ratio);
                art.rectTransform.anchoredPosition=new Vector2(x,760*ratio*(hero.cutInFaceFromTop-.5f));
            }
            return art.rectTransform;
        }
        var echo=Portrait(0,accent);
        var art=Portrait(0,Color.white);
        float portraitY=art.anchoredPosition.y;
        var banner=Box(stage,"Nameplate",0,0,825,height*.85f,new Color(.035f,.01f,.075f,.94f)).rectTransform;
        banner.localRotation=Quaternion.Euler(0,0,2);
        Label(banner,hero.characterName.ToUpperInvariant()+"    /    "+(last && critical ? "CRITICAL" : "OC CRAWLER"),0,height*.285f,750,46,32,accent);
        Label(banner,last ? "LAST STAND" : "CRITICAL",0,3,775,height*.44f,137,Color.white);
        Box(banner,"Rule",0,-height*.205f,654,4,accent);
        Label(banner,skill.skillName.ToUpperInvariant(),0,-height*.31f,780,54,41,accent);
        float duration=last ? 1.32f : .77f;
        for(float t=0;t<duration;t+=Time.deltaTime)
        {
            float p=t/duration;
            float enter=1-Mathf.Pow(1-Mathf.Clamp01(p*5),3);
            float exit=Mathf.SmoothStep(0,1,(p-.79f)/.21f);
            shade.color=new Color(.01f,0,.03f,.86f*enter*(1-exit));
            var scale=cutInAnchor ? cutInAnchor.localScale : Vector3.one;
            slash.anchoredPosition=cutInAnchor ? cutInAnchor.anchoredPosition : Vector2.zero;
            slash.localScale=new Vector3(scale.x,scale.y*Mathf.Max(.002f,enter*(1-exit)),1);
            float move=(1-enter)*650-exit*800;
            art.anchoredPosition=portraitOffset+new Vector2(impactMotion*(47*p-move),portraitY);
            echo.anchoredPosition=art.anchoredPosition-Vector2.right*(22+impactMotion*65*(1-enter));
            banner.anchoredPosition=nameplateOffset+Vector2.right*(impactMotion*(move-30*p));
            for(int i=0;i<streaks.Length;i++)
                streaks[i].anchoredPosition=new Vector2(Mathf.Repeat(i*317-t*(1200+80*i)*impactMotion,2600)-1300,((i*17)%27/27f-.5f)*height);
            yield return null;
        }
        ClearCinema();
    }

    IEnumerator Impact(bool last)
    {
        if(impactMotion<=0) yield break;
        var root=Overlay("Aftershock",90);
        film=root.gameObject;
        var wash=Box(root,"Burst",0,0,9000,9000,Color.clear);
        impactCamera=Camera.main;
        if(impactCamera) cameraHome=impactCamera.transform.position;
        for(float t=0;t<.22f;t+=Time.deltaTime)
        {
            float k=Mathf.Pow(1-t/.22f,2)*impactMotion;
            wash.color=new Color(1,.88f,1,k*.32f);
            if(impactCamera) impactCamera.transform.position=cameraHome+
                new Vector3(.105f*Mathf.Sin(t*105),.065f*Mathf.Cos(t*135),last ? .48f : .29f)*k;
            yield return null;
        }
        ClearCinema();
    }
}
