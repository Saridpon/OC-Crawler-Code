using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using System;
using System.Linq;

public sealed partial class CrawlerRoom
{
    [SerializeField] GameObject homeCanvas;
    [SerializeField] Text homeFooter;
    RectTransform page;
    Font face;
    static readonly Color Cream=new(1,.94f,.86f), Violet=new(.65f,.43f,1), Ink=new(.055f,.027f,.094f), Purple=new(.32f,.115f,.63f);

    void ClearPage()
    {
        refreshLobby=null;
        refreshCrew=null;
        if (page) { page.gameObject.SetActive(false); Destroy(page.gameObject); }
    }

    void Page(bool background=true)
    {
        ClearPage();
        if (homeCanvas) homeCanvas.SetActive(false);
        if (!EventSystem.current)
            new GameObject("Menu Input",typeof(EventSystem),typeof(InputSystemUIInputModule));
        var canvas=new GameObject("Crawler Menu",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        page=(RectTransform)canvas.transform;
        canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        canvas.GetComponent<Canvas>().sortingOrder=110;
        var scaler=canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1600,900);
        scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        face=Resources.Load<Font>("Fonts/OCCrawler");
        if (!background) return;
        Panel(0,0,5000,5000,Ink);
        var backdrop=Resources.Load<EndlessData>("EndlessRun").backdrop;
        if (backdrop)
        {
            var art=Node<RawImage>("Dungeon",0,0,1800,1012);
            art.texture=backdrop;
            art.color=new Color(.48f,.34f,.62f,.42f);
        }
        Panel(0,0,1510,824,new Color(.043f,.012f,.08f,.74f));
        Panel(0,405,1496,2,Violet);
        Panel(0,-405,1496,2,Violet);
    }

    T Node<T>(string id,float x,float y,float w,float h) where T:Graphic
    {
        var g=new GameObject(id,typeof(RectTransform)).AddComponent<T>();
        g.transform.SetParent(page,false);
        g.rectTransform.sizeDelta=new Vector2(w,h);
        g.rectTransform.anchoredPosition=new Vector2(x,y);
        g.raycastTarget=false;
        return g;
    }

    Image Panel(float x,float y,float w,float h,Color color)
    {
        var g=Node<Image>("Panel",x,y,w,h);
        g.color=color;
        return g;
    }

    Text Line(string value,float x,float y,float w,float h,int size,Color color)
    {
        var t=Node<Text>("Label",x,y,w,h);
        t.font=face;
        t.text=value;
        t.color=color;
        t.alignment=TextAnchor.MiddleCenter;
        t.resizeTextForBestFit=true;
        t.resizeTextMinSize=12;
        t.resizeTextMaxSize=t.fontSize=size;
        return t;
    }

    Button ButtonAt(string label,float x,float y,float width,Action click,bool enabled=true,float height=64)
    {
        return MakeButton(label,x,y,width,click,enabled,height,out _);
    }

    Button MakeButton(string label,float x,float y,float width,Action click,bool enabled,float height,out Text caption)
    {
        var image=Panel(x,y,width,height,enabled?Purple:Ink);
        image.name=label;
        image.raycastTarget=true;
        var button=image.gameObject.AddComponent<Button>();
        button.targetGraphic=image;
        button.interactable=enabled;
        var colors=button.colors;
        colors.highlightedColor=new Color(1,.8f,.56f);
        colors.pressedColor=Violet;
        button.colors=colors;
        button.onClick.AddListener(()=>{ Sfx.Play(Cue.Click); click(); });
        caption=Line(label,x,y,width-12,height-5,27,enabled?Cream:Violet);
        return button;
    }

    void Home()
    {
        ClearPage();
        readyMask=revision=0;
        seat=0; busy=networked=host=false; roomCode="";
        Array.Fill(owners,-1);
        Array.Fill(teams,Absent);
        Array.Fill(lines,-1);
        Array.Clear(names,0,names.Length);
        homeCanvas.SetActive(true);
        if (!string.IsNullOrEmpty(Notice)) homeFooter.text=Notice;
        Notice=null;
    }

    public void PlaySolo()
    {
        homeCanvas.SetActive(false);
        SceneManager.LoadSceneAsync("CharacterSelect");
    }

    public void OpenVersus() { duel=true; Options(); }
    public void OpenCoop() { duel=false; Options(); }

    void Options()
    {
        Page();
        Line(duel?"VERSUS":"CO-OP",0,310,1200,110,80,Cream);
        Line(duel?"TEAM PVP   /   2-8 PLAYERS   /   4 HEROES PER TEAM":"CO-OP   /   1-4 PLAYERS   /   SHARED PARTY",0,222,1080,55,25,Violet);
        Line("PLAYER NAME",-344,139,330,56,28,Cream);
        Panel(145,139,574,64,Violet);
        var nameBox=Panel(145,139,570,60,Ink);
        nameBox.raycastTarget=true;
        var nickname=nameBox.gameObject.AddComponent<InputField>();
        var value=Line("",0,0,542,54,30,Cream);
        var placeholder=Line("Enter name   /   optional",0,0,542,54,24,Violet);
        value.transform.SetParent(nameBox.transform,false);
        placeholder.transform.SetParent(nameBox.transform,false);
        value.supportRichText=false;
        value.resizeTextForBestFit=false;
        nickname.textComponent=value;
        nickname.placeholder=placeholder;
        nickname.characterLimit=NameLimit;
        nickname.text=PlayerPrefs.GetString("Crawler.DisplayName","");
        void Enter(string code,(int,int)? ticket=null)
        {
            localName=CleanName(nickname.text);
            PlayerPrefs.SetString("Crawler.DisplayName",localName);
            PlayerPrefs.Save();
            Connect(code,ticket);
        }
        ButtonAt("HOST ROOM",-300,44,460,()=>Enter(""));
        var area=Panel(220,44,300,64,Ink);
        area.raycastTarget=true;
        var input=area.gameObject.AddComponent<InputField>();
        var label=Line("",220,44,280,60,32,Cream);
        label.transform.SetParent(area.transform,false);
        label.rectTransform.anchoredPosition=Vector2.zero;
        label.resizeTextForBestFit=false;
        var hint=Line("ROOM CODE",220,44,280,60,24,Violet);
        hint.transform.SetParent(area.transform,false);
        hint.rectTransform.anchoredPosition=Vector2.zero;
        input.textComponent=label;
        input.placeholder=hint;
        input.characterLimit=12;
        input.contentType=InputField.ContentType.Alphanumeric;
        ButtonAt("JOIN",464,44,160,()=>{
            string code=input.text.Trim().ToUpperInvariant();
            if (code.Length>0) Enter(code);
        });
        Line("ON THIS DEVICE",0,-86,960,46,22,Violet);
        ButtonAt(duel?"LOCAL VERSUS   /   PASS AND PLAY":"LOCAL CO-OP   /   ONE PLAYER",0,-169,670,()=>{
            host=true; teams[0]=0; if (duel) teams[1]=1; Settle(); Lobby();
        });
        if (ReadTicket(out string last,out var secret))
            ButtonAt("REJOIN LAST BATTLE",0,-246,670,()=>Enter(last,secret),true,56);
        ButtonAt("BACK",0,-336,240,Home);
    }

    void MessagePage(string message)
    {
        Page();
        Line(message,0,40,1180,270,35,Cream);
        ButtonAt("BACK",0,-214,270,()=>{link?.Dispose(); link=null; Home();});
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void OC_CopyRoomCode(string code);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int OC_CopyRoomStatus();
#endif

    System.Collections.IEnumerator CopyRoomCode(Button button,Text label)
    {
        if (!button.interactable || string.IsNullOrEmpty(roomCode)) yield break;
        button.interactable=false;
        bool copied;
#if UNITY_WEBGL && !UNITY_EDITOR
        label.text="COPYING";
        OC_CopyRoomCode(roomCode);
        float timeout=Time.realtimeSinceStartup+8f;
        while (button && OC_CopyRoomStatus()==0 && Time.realtimeSinceStartup<timeout)
            yield return null;
        if (!button) yield break;
        copied=OC_CopyRoomStatus()==1;
#else
        GUIUtility.systemCopyBuffer=roomCode;
        copied=GUIUtility.systemCopyBuffer==roomCode;
#endif
        label.text=copied?"COPIED!":"TRY AGAIN";
        label.color=copied?Mint:Cream;
        yield return new WaitForSecondsRealtime(1.6f);
        if (!button) yield break;
        label.text="COPY";
        label.color=Cream;
        button.interactable=true;
    }

    Action refreshCrew;

    // In battle: the way out, players who are away, and the cover while the connection is rebuilt.
    void BackButton()
    {
        Page(false);
        ButtonAt(started?"LEAVE":"MENU",-732,421,122,()=>Leave(),true,44);
        if (!networked) return;
        var watching=Line("SPECTATING",-732,386,122,24,17,Mint);
        var rows=Enumerable.Range(0,Seats).Select(id=>{
            var back=Panel(0,0,236,42,new Color(.055f,.027f,.094f,.92f));
            var label=Line("",0,0,228,38,16,Cream);
            var take=MakeButton("",0,0,228,()=>TakeControl(id),true,38,out var caption);
            return (back,label,take,caption);
        }).ToArray();
        var veil=Panel(0,0,5000,5000,new Color(.03f,.01f,.06f,.86f));
        veil.raycastTarget=true;
        var notice=Line("CONNECTION LOST\n\nReconnecting...",0,60,900,200,38,Cream);
        var leave=ButtonAt("LEAVE",0,-110,270,()=>Leave());
        var leaveLabel=page.GetChild(page.childCount-1).gameObject;
        refreshCrew=()=>{
            watching.gameObject.SetActive(!Plays(seat));
            int line=0;
            for (int id=0;id<Seats;id++)
            {
                var (back,label,take,caption)=rows[id];
                bool away=Present(id) && Plays(id) && !Here(id), free=away && MayStandIn(seat,id);
                back.gameObject.SetActive(away);
                label.gameObject.SetActive(away && !free);
                take.gameObject.SetActive(free);
                caption.gameObject.SetActive(free);
                if (!away) continue;
                // Under the turn order, three in a row.
                var spot=new Vector2(200+240*(line%3),317-44*(line/3));
                line++;
                foreach (var g in new Component[]{back,label,take,caption}) ((RectTransform)g.transform).anchoredPosition=spot;
                caption.text=$"TAKE CONTROL OF  {PlayerLabel(id)}";
                label.text=standIn[id]==id ? $"{PlayerLabel(id)}   OFFLINE" : $"{PlayerLabel(standIn[id])}   PLAYS FOR   {PlayerLabel(id)}";
            }
            foreach (var g in new[]{veil.gameObject,notice.gameObject,leave.gameObject,leaveLabel}) g.SetActive(rejoining);
        };
        refreshCrew();
    }

    void Result(string outcome)
    {
        Page();
        Line(duel?"VERSUS":"CO-OP",0,193,1200,90,48,Violet);
        Line(outcome,0,42,1350,175,96,Cream);
        ButtonAt("MAIN MENU",0,-176,426,()=>Leave());
    }
}
