using System;
using System.Collections.Generic;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class OpenBonkMapScannerUi : MonoBehaviour
{
    private static OpenBonkMapScannerUi instance;
    private OpenBonkMapScannerRuntime Run => OpenBonkMapScannerRuntime.Instance;
    private GameObject canvasObject, panel, strip;
    private RectTransform content;
    private Button opener, linkedStart, stopButton;
    public static bool IsOpen => instance != null && (instance.open || instance.Run.Searching);
    private Navigation savedNavigation;
    private TextMeshProUGUI summary, stripText, validation;
    private readonly List<Selectable> controls = new List<Selectable>();
    private readonly List<Action> valueRefreshers = new List<Action>();
    private GameObject feedback, feedbackReturn;
    private TextMeshProUGUI feedbackTitle, feedbackMessage;
    private Button feedbackClose;
    private bool open, confirm, pendingSkip, advanced;
    private int tab, preset, revision = -1;
    private OpenBonkMapScannerRuntime.Phase previous;
    private static readonly Color Ink = new Color32(245,239,219,255), Accent = new Color32(155,218,159,255), Card = new Color32(35,45,41,255);
    private bool Spanish => (LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en").StartsWith("es", StringComparison.OrdinalIgnoreCase);
    private string T(string en, string es) => Spanish ? es : en;
    private void Awake() { instance = this; }
    public static bool HandleInput()
    {
        if (instance == null || !OpenBonkMapScanner.Enabled || (!instance.open && !instance.Run.Searching)) return false;
        if (MyInputManager.GetButtonDown(MyInputManager.UICancel) || MyInputManager.GetButtonDown(MyInputManager.UIAbort))
        {
            if(instance.feedback != null && instance.feedback.activeSelf) instance.CloseFeedback();
            else if (instance.Run.Searching) { instance.Run.Stop("Stopped"); instance.Show(); }
            else if (!TouchScreenKeyboard.visible) instance.Hide();
        }
        return true;
    }
    private void Update()
    {
        if (Run == null) return;
        var pause = UiManager.Instance != null ? UiManager.Instance.pause : null;
        bool playing = GameManager.Instance != null && GameManager.Instance.IsPlaying() && !GameManager.Instance.isGameOver;
        bool available = OpenBonkMapScanner.Enabled && playing;
        if (!available && !Run.Searching)
        {
            if (canvasObject != null) canvasObject.SetActive(false);
            open = false; Unlink(); return;
        }
        if (canvasObject == null) Build();
        canvasObject.SetActive(true);
        bool atPause = available && pause != null && pause.IsPaused() && pause.main.activeInHierarchy;
        if (Run.Searching && open) { open = false; panel.SetActive(false); }
        if (Run.Searching && feedback != null && feedback.activeSelf) feedback.SetActive(false);
        if (previous != Run.State && (Run.State == OpenBonkMapScannerRuntime.Phase.Matched || Run.State == OpenBonkMapScannerRuntime.Phase.Error || Run.State == OpenBonkMapScannerRuntime.Phase.Suspended) && atPause) {
            Show();
            if(Run.State==OpenBonkMapScannerRuntime.Phase.Matched && Run.Restarts==0)
                ShowFeedback(T("This map already matches", "Este mapa ya coincide"),T("No reroll was needed. Choose Play this map to continue, or Skip this map to look for another match.", "No hizo falta reiniciar. Elegí Jugar este mapa o Saltar este mapa para buscar otro."));
        }
        previous = Run.State;
        if (open && !atPause) Hide();
        opener.gameObject.SetActive(atPause && !open && !Run.Searching);
        if (atPause && !open && !Run.Searching) Link(pause); else Unlink();
        if (strip.activeSelf != Run.Searching) {
            strip.SetActive(Run.Searching);
            if (Run.Searching) EventSystem.current?.SetSelectedGameObject(stopButton.gameObject);
        }
        if (Run.Searching) stripText.text = T("Searching", "Buscando") + $"  •  {Run.Attempts}/{Run.Settings.attemptLimit}  •  {Run.Elapsed:0}s\n" + Short(Run.Message, 180);
        if (open && revision != Run.Revision) { revision = Run.Revision; RefreshValues(); }
    }
    private void Link(PauseUi pause)
    {
        var start = pause.mainWindow?.startBtn?.GetButton(); if (linkedStart == start) return;
        Unlink(); linkedStart = start; if (start == null) return;
        savedNavigation = start.navigation; var nav = savedNavigation;
        if (nav.mode == Navigation.Mode.Automatic) { nav.selectOnUp = start.FindSelectableOnUp(); nav.selectOnDown = start.FindSelectableOnDown(); nav.selectOnLeft = start.FindSelectableOnLeft(); }
        nav.mode = Navigation.Mode.Explicit; nav.selectOnRight = opener; start.navigation = nav;
        nav = opener.navigation; nav.mode = Navigation.Mode.Explicit; nav.selectOnLeft = start; opener.navigation = nav;
    }
    private void Unlink() { if (linkedStart != null) { var nav = linkedStart.navigation; nav.selectOnRight = savedNavigation.selectOnRight; linkedStart.navigation = nav; } linkedStart = null; }
    private void Build()
    {
        canvasObject = new GameObject("Map scanner canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 460;
        var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight = 1;
        opener = Button(canvasObject.transform, T("Map Scanner", "Buscador de mapas"), 1650,145,360,82, Show);
        panel = new GameObject("Scanner panel", typeof(RectTransform), typeof(Image)); panel.transform.SetParent(canvasObject.transform, false);
        var bounds = (RectTransform)panel.transform; bounds.anchorMin = Vector2.zero; bounds.anchorMax = Vector2.one; bounds.offsetMin = bounds.offsetMax = Vector2.zero;
        panel.GetComponent<Image>().color = new Color32(15,27,34,255); panel.SetActive(false); panel.AddComponent<Window>();
        strip = new GameObject("Search status", typeof(RectTransform), typeof(Image)); strip.transform.SetParent(canvasObject.transform, false);
        var sr = (RectTransform)strip.transform; sr.anchorMin = sr.anchorMax = new Vector2(.5f,1); sr.pivot = new Vector2(.5f,1); sr.anchoredPosition = new Vector2(0,-35); sr.sizeDelta = new Vector2(1500,160);
        sr.anchorMin = Vector2.zero; sr.anchorMax = Vector2.one; sr.offsetMin = sr.offsetMax = Vector2.zero;
        strip.GetComponent<Image>().color = new Color32(8,23,27,255);
        strip.SetActive(false); strip.AddComponent<Window>();
        var bar = Box(strip.transform, "Search controls", 0,0,1500,160);
        var br = (RectTransform)bar.transform; br.anchorMin = br.anchorMax = new Vector2(.5f,1); br.pivot = new Vector2(.5f,1); br.anchoredPosition = new Vector2(0,-35);
        stripText = Text(bar.transform, "", 510,80,980,130,27);
        stopButton = Button(bar.transform,T("Stop", "Detener"),1110,80,180,75,()=>{Run.Stop(); Show();});
        var edit = Button(bar.transform,T("Edit", "Editar"),1350,80,220,75,()=>{Run.Stop("Editing targets"); Show();});
        var nav = stopButton.navigation; nav.mode = Navigation.Mode.Explicit; nav.selectOnRight = nav.selectOnDown = edit; stopButton.navigation = nav;
        nav = edit.navigation; nav.mode = Navigation.Mode.Explicit; nav.selectOnLeft = nav.selectOnUp = stopButton; edit.navigation = nav;
        strip.SetActive(false);
    }
    public void Show()
    {
        if (!OpenBonkMapScanner.Enabled) return;
        if (canvasObject == null) Build();
        if (Run.Searching) Run.Stop("Editing targets");
        if(feedback!=null)feedback.SetActive(false);
        // Opening an already matched map must keep its result semantics.
        open = true; confirm = false; tab = Run.Settings.scores ? 1 : 0; panel.SetActive(true); Unlink(); Draw();
    }
    private void Hide()
    {
        if (!Run.Save()) { UpdateSummary(); return; }
        open = false; confirm = false; panel.SetActive(false); if(feedback!=null)feedback.SetActive(false);
        if (opener != null) { opener.gameObject.SetActive(true); EventSystem.current?.SetSelectedGameObject(opener.gameObject); }
    }
    private void Draw()
    {
        revision=Run.Revision;
        int focus=controls.FindIndex(x=>x!=null&&EventSystem.current?.currentSelectedGameObject==x.gameObject);
        if(content!=null){content.gameObject.SetActive(false);Destroy(content.gameObject);}
        controls.Clear();valueRefreshers.Clear();var go=new GameObject("Scanner content",typeof(RectTransform));go.transform.SetParent(panel.transform,false);
        content=(RectTransform)go.transform;content.anchorMin=content.anchorMax=new Vector2(.5f,.5f);content.sizeDelta=new Vector2(1920,1080);
        Text(content,T("Map Scanner","Buscador de mapas"),475,1010,690,65,44);
        Text(content,T("Choose what makes a good starting map.","Elegí qué buscar en el mapa inicial."),1350,1010,840,50,27);
        for(int i=0;i<3;i++){int value=i;var button=Control(T(new[]{"Minimum counts","Score search","Search history"}[i],new[]{"Cantidades mínimas","Buscar por puntos","Historial"}[i]),330+i*340,925,310,65,()=>{tab=value;confirm=false;if(value<2)Run.Settings.scores=value==1;Draw();});
            if(tab==i){var colors=button.colors;colors.normalColor=new Color32(47,79,70,255);button.colors=colors;}}
        Box(content,"Current map",1480,575,640,580).color=new Color32(27,44,49,255);
        summary=Text(content,"",1480,575,580,520,28);
        validation=Text(content,"",1480,210,580,140,24);
        Button confirmStart=null;
        if(confirm){
            Text(content,T("Start a new search?","¿Iniciar una búsqueda?"),600,755,940,65,39);
            Text(content,T("Unmatched maps will be discarded.\nYour character, map and difficulty stay the same.","Los mapas que no coincidan se descartarán.\nSe mantienen personaje, mapa y dificultad."),600,635,940,130,29);
            confirmStart=Control(T("Start search","Iniciar búsqueda"),440,435,400,85,()=>Begin(pendingSkip));
            Control(T("Cancel","Cancelar"),920,435,300,85,()=>{confirm=false;Draw();});
        }else if(tab==0)Targets();else if(tab==1)Scores();else Session();
        if(!confirm){
            Control(T("Back","Volver"),275,95,250,75,Hide);
            Control(T("Play this map","Jugar este mapa"),650,95,420,75,()=>{if(Run.Ready&&Run.Save()){Hide();Run.Play();}});
            Control(T("Search maps","Buscar mapas"),1190,95,490,75,()=>RequestSearch(false));
            Control(T("Skip this map","Saltar este mapa"),1640,95,340,75,()=>RequestSearch(true));
        }
        for(int i=0;i<controls.Count;i++){var nav=controls[i].navigation;nav.mode=Navigation.Mode.Explicit;nav.selectOnDown=nav.selectOnRight=controls[(i+1)%controls.Count];nav.selectOnUp=nav.selectOnLeft=controls[(i+controls.Count-1)%controls.Count];controls[i].navigation=nav;}
        EventSystem.current?.SetSelectedGameObject(confirmStart!=null?confirmStart.gameObject:controls[Mathf.Clamp(focus,0,controls.Count-1)].gameObject);UpdateSummary();
    }
    private void RequestSearch(bool skip)
    {
        string error=Run.SearchBlockReason();
        if(error!=null){ShowFeedback(T("Cannot start search","No se puede buscar"),error+"\n\n"+T("Change your requirements, then try again.","Cambiá los requisitos e intentá de nuevo."));return;}
        pendingSkip=skip;confirm=true;Draw();
    }
    private void Begin(bool skip)
    {
        if(Run.StartSearch(skip)){previous=Run.State;open=false;panel.SetActive(false);EventSystem.current?.SetSelectedGameObject(null);}
        else ShowFeedback(T("Search did not start","La búsqueda no comenzó"),Run.Message);
    }
    private void ShowFeedback(string title,string message)
    {
        if(feedback==null){
            feedback=new GameObject("Scanner feedback",typeof(RectTransform),typeof(Image));feedback.transform.SetParent(canvasObject.transform,false);
            var r=(RectTransform)feedback.transform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
            feedback.GetComponent<Image>().color=new Color(0,0,0,.8f);feedback.SetActive(false);feedback.AddComponent<Window>();
            var root=new GameObject("Dialog layout",typeof(RectTransform));root.transform.SetParent(feedback.transform,false);
            var layout=(RectTransform)root.transform;layout.anchorMin=layout.anchorMax=new Vector2(.5f,.5f);layout.sizeDelta=new Vector2(1920,1080);
            Box(root.transform,"Message",960,540,1160,510).color=new Color32(27,44,49,255);
            feedbackTitle=Text(root.transform,"",960,715,1030,70,40);
            feedbackMessage=Text(root.transform,"",960,550,1030,220,32);
            feedbackClose=Button(root.transform,T("Got it","Entendido"),960,355,400,80,CloseFeedback);
            var nav=feedbackClose.navigation;nav.mode=Navigation.Mode.None;feedbackClose.navigation=nav;
        }
        feedbackReturn=EventSystem.current?.currentSelectedGameObject;
        feedbackTitle.text=title;feedbackMessage.text=message;feedback.SetActive(true);
        EventSystem.current?.SetSelectedGameObject(feedbackClose.gameObject);
    }
    private void CloseFeedback()
    {
        feedback.SetActive(false);
        if(feedbackReturn!=null&&feedbackReturn.activeInHierarchy)EventSystem.current?.SetSelectedGameObject(feedbackReturn);
    }
    private void RefreshValues()
    {
        foreach(var refresh in valueRefreshers)refresh();
        UpdateSummary();
    }
    private int Cap(int key)=>Math.Min(100,Run.Limits?.maximum[key]??100);
    private void Targets()
    {
        var s=Run.Settings;
        Text(content,T("All minimum counts in a rule must be met.","Deben cumplirse todos los mínimos de una regla."),625,850,970,45,28);
        if(s.targets.Count==0){Control(T("Add a rule","Añadir regla"),600,730,600,70,()=>{s.targets.Add(new OpenBonkMapScanner.Target());preset=0;Draw();});return;}
        preset=Mathf.Clamp(preset,0,s.targets.Count-1);var t=s.targets[preset];
        Control("<",190,785,65,60,()=>{preset=(preset+s.targets.Count-1)%s.targets.Count;Draw();});Name(t);
        Control(">",1050,785,65,60,()=>{preset=(preset+1)%s.targets.Count;Draw();});
        Text(content,T("At least","Al menos"),700,715,210,40,26);
        Text(content,advanced?T("At most","Como máximo"):T("Map limit","Límite del mapa"),1000,715,230,40,26);
        for(int i=0;i<6;i++){int k=i;float y=660-i*60;
            Text(content,Key(i),350,y,365,45,28);
            Step(()=>t.minimum[k]==0?T("Any","Cualquiera"):t.minimum[k].ToString(),700,y,()=>{t.minimum[k]=Math.Max(0,t.minimum[k]-1);RefreshValues();},()=>{t.minimum[k]=Math.Min(Cap(k),t.minimum[k]+1);if(t.maximum[k]>=0)t.maximum[k]=Math.Max(t.maximum[k],t.minimum[k]);RefreshValues();});
            if(advanced)Step(()=>t.maximum[k]<0?T("Any","Sin límite"):t.maximum[k].ToString(),1000,y,()=>{t.maximum[k]=t.maximum[k]<=t.minimum[k]?-1:t.maximum[k]-1;RefreshValues();},()=>{t.maximum[k]=Math.Min(Cap(k),t.maximum[k]<0?t.minimum[k]:t.maximum[k]+1);RefreshValues();});
            else Text(content,Run.Limits==null?"?":"0 - "+Run.Limits.maximum[i],1000,y,180,45,27);
        }
        Control(advanced?T("Fewer options","Menos opciones"):T("Advanced limits","Límites avanzados"),350,275,400,55,()=>{advanced=!advanced;Draw();});
        if(advanced){
            Text(content,T("Moais + Shady Guys, at least","Moais + Shady Guy, al menos"),420,215,540,40,24);
            Step(()=>t.combined.ToString(),850,215,()=>{t.combined=Math.Max(0,t.combined-1);RefreshValues();},()=>{t.combined=Math.Min(100,t.combined+1);RefreshValues();});
            Control(t.enabled?T("Rule on","Regla activa"):T("Rule off","Regla inactiva"),650,275,170,55,()=>{t.enabled=!t.enabled;Draw();});
            Control(T("Add","Añadir"),850,275,150,55,()=>{if(s.targets.Count<12){s.targets.Add(new OpenBonkMapScanner.Target{name="Rule "+(s.targets.Count+1)});preset=s.targets.Count-1;Draw();}});
            Control(T("Delete","Borrar"),1030,275,150,55,()=>{s.targets.RemoveAt(preset);preset=0;Draw();});
        }else{
            bool extra=t.combined>0||Array.Exists(t.maximum,x=>x>=0);
            Text(content,extra?T("Upper / combined limits are active. Open Advanced to edit.","Hay límites extra activos. Abrí Avanzados para editarlos."):T("Any means no requirement. Limits are shared, not guaranteed.","Cualquiera: sin requisito. Los límites son compartidos."),625,215,970,55,23);
        }
        Text(content,$"{T("Rule","Regla")} {preset+1}/{s.targets.Count}  -  "+(t.enabled?T("On","Activa"):T("Off","Inactiva"))+(s.targets.Count>1?T(". Any enabled rule can match.",". Basta una regla activa."):""),625,170,970,35,22);
    }
    private void Scores()
    {
        var s=Run.Settings;
        Text(content,T("Score mode: count rules are not used.","Modo puntos: no se usan las reglas de cantidades."),625,850,970,45,28);
        Text(content,T("Target score","Puntaje objetivo"),380,780,480,45,30);Step(()=>s.threshold.ToString("0.##"),900,780,()=>{s.threshold=Math.Max(0,s.threshold-1);RefreshValues();},()=>{s.threshold=Math.Min(10000,s.threshold+1);RefreshValues();});
        Text(content,T("Also require microwaves","Microondas requeridos"),400,715,520,45,27);Step(()=>s.requiredMicrowaves==0?T("Any","Cualquiera"):s.requiredMicrowaves.ToString(),900,715,()=>{s.requiredMicrowaves=Math.Max(0,s.requiredMicrowaves-1);RefreshValues();},()=>{s.requiredMicrowaves=Math.Min(Cap(0),s.requiredMicrowaves+1);RefreshValues();});
        Text(content,T("Points per shrine","Puntos por santuario"),625,650,970,45,27);
        for(int i=1;i<6;i++){int k=i;float y=590-(i-1)*60;Text(content,Key(i),380,y,480,45,27);Step(()=>s.weights[k].ToString("0.##"),900,y,()=>{s.weights[k]=Math.Max(-100,s.weights[k]-.5f);RefreshValues();},()=>{s.weights[k]=Math.Min(100,s.weights[k]+.5f);RefreshValues();});}
        Text(content,T("1 microwave: score multiplier","1 microondas: multiplicador"),420,275,560,40,24);Step(()=>s.oneMicrowave.ToString("0.##"),900,275,()=>{s.oneMicrowave=Math.Max(0,s.oneMicrowave-.25f);RefreshValues();},()=>{s.oneMicrowave=Math.Min(10,s.oneMicrowave+.25f);RefreshValues();});
        Text(content,T("2+ microwaves: score multiplier","2+ microondas: multiplicador"),420,215,560,40,24);Step(()=>s.twoMicrowaves.ToString("0.##"),900,215,()=>{s.twoMicrowaves=Math.Max(0,s.twoMicrowaves-.25f);RefreshValues();},()=>{s.twoMicrowaves=Math.Min(10,s.twoMicrowaves+.25f);RefreshValues();});
        Text(content,T("Add shrine points, then apply the microwave multiplier.","Sumá los puntos y aplicá el multiplicador de microondas."),625,165,970,35,22);
    }
    private void Session()
    {
        Text(content,T("Stop after this many maps","Detener tras esta cantidad de mapas"),420,820,560,55,29);Step(()=>Run.Settings.attemptLimit.ToString(),930,820,()=>{Run.Settings.attemptLimit=Math.Max(1,Run.Settings.attemptLimit-10);RefreshValues();},()=>{Run.Settings.attemptLimit=Math.Min(10000,Run.Settings.attemptLimit+10);RefreshValues();});
        Text(content,Run.Settings.scores?T("Active search: score","Búsqueda activa: puntos"):T("Active search: minimum counts","Búsqueda activa: cantidades mínimas"),625,750,970,45,26);
        string history=Run.History.Count==0?T("No search yet. Set your requirements, then choose Search maps.","Sin búsquedas. Elegí tus requisitos y pulsá Buscar mapas."):string.Join("\n\n",Run.History.GetRange(0,Math.Min(5,Run.History.Count)).ConvertAll(x=>Short(x.Replace("\n","; "),110)));
        Text(content,history,625,455,970,500,26);
    }
    private static string Short(string value,int length)=>value!=null&&value.Length>length?value.Substring(0,length-3)+"...":value;
    private string Key(int i)=>Spanish?new[]{"Microondas","Moais","Shady Guy","Maldiciones de jefe","Santuarios imán","Desafíos"}[i]:new[]{"Microwaves","Moais","Shady Guys","Boss curses","Magnet shrines","Challenges"}[i];
    private void UpdateSummary()
    {
        if(summary==null)return;
        string text=T("Current map","Mapa actual")+"\n"+(MapController.currentMap?.GetName()??"")+" - "+T("Tier","Nivel")+" "+((MapController.runConfig?.mapTierIndex??0)+1)+"\n\n";
        var counts=Run.Counts;if(counts!=null)for(int i=0;i<6;i++)text+=Key(i)+": "+counts[i]+"\n";
        text+="\n"+Short(Run.Message,90);
        if(Run.Attempts>0)text+=$"\n{Run.Attempts} {T("maps checked","mapas revisados")} / {Run.Elapsed:0}s";
        summary.text=text;
        // Validation lives below the map card, away from editable rule rows.
        string hint;
        if(!Run.Supported)hint=T("Search works on Forest / Desert starting stages.","Buscá en la primera etapa de Bosque / Desierto.");
        else if(!Run.CanSearch(out string error))hint=T("Cannot search: ","No se puede buscar: ")+error;
        else if(Run.Limits==null)hint=T("Map limits are unavailable. Search may take a long time.","Límites no disponibles. La búsqueda puede tardar.");
        else {
            hint=$"{Run.Limits.shrineSlots} "+T("shared shrine slots.\nMoais, Shady Guys, curses, magnets and challenges share them.","espacios compartidos.\nMoais, Shady Guy, maldiciones, imanes y desafíos los comparten.");
            if(!Run.Settings.scores&&Run.Settings.targets.Exists(t=>t.enabled&&(t.minimum[1]>=9||t.minimum[2]>=9)))hint+="\n"+T("9+ of one type is very rare. No match is guaranteed.","9+ de un tipo es muy raro. No se garantiza un resultado.");
        }
        validation.text=Short(hint,260);
        validation.color=Run.CanSearch(out _)?Ink:(Color)new Color32(255,195,120,255);
    }
    private void Name(OpenBonkMapScanner.Target target)
    {
        var image=Box(content,"Rule name",625,785,730,60);var field=image.gameObject.AddComponent<TMP_InputField>();
        var label=Text(image.transform,target.name,365,30,690,55,28);field.textViewport=(RectTransform)image.transform;field.textComponent=label;field.characterLimit=40;field.text=target.name;
        field.onEndEdit.AddListener(value=>{target.name=string.IsNullOrWhiteSpace(value)?"Custom rule":value.Trim();});controls.Add(field);
    }
    private void Step(Func<string> value,float x,float y,Action down,Action up)
    {
        Control("-",x-90,y,60,48,down);
        var label=Text(content,value(),x,y,100,45,26);
        valueRefreshers.Add(()=>label.text=value());
        Control("+",x+90,y,60,48,up);
    }
    private Button Control(string text,float x,float y,float w,float h,Action action){var b=Button(content,text,x,y,w,h,action);controls.Add(b);return b;}
    private static Image Box(Transform parent,string name,float x,float y,float w,float h)
    {
        var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);var r=(RectTransform)go.transform;r.anchorMin=r.anchorMax=Vector2.zero;r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);var image=go.GetComponent<Image>();image.color=Card;return image;
    }
    private static TextMeshProUGUI Text(Transform parent,string text,float x,float y,float w,float h,int size)
    {
        var go=new GameObject("Label",typeof(RectTransform),typeof(TextMeshProUGUI));go.transform.SetParent(parent,false);var r=(RectTransform)go.transform;r.anchorMin=r.anchorMax=Vector2.zero;r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);
        var t=go.GetComponent<TextMeshProUGUI>();t.font=TMP_Settings.defaultFontAsset;t.text=text;t.fontSize=size;t.enableAutoSizing=true;t.fontSizeMin=20;t.fontSizeMax=size;t.color=Ink;t.richText=false;t.raycastTarget=false;t.alignment=TextAlignmentOptions.MidlineLeft;return t;
    }
    private static Button Button(Transform parent,string text,float x,float y,float w,float h,Action action)
    {
        var image=Box(parent,text,x,y,w,h);var b=image.gameObject.AddComponent<Button>();b.targetGraphic=image;image.color=Color.white;var colors=b.colors;colors.normalColor=Card;colors.selectedColor=colors.highlightedColor=new Color32(66,118,77,255);b.colors=colors;b.onClick.AddListener(()=>action());
        var t=Text(image.transform,text,0,0,w-16,h-8,28);t.alignment=TextAlignmentOptions.Center;var r=(RectTransform)t.transform;r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);return b;
    }
    private void OnDestroy(){Unlink();if(instance==this)instance=null;}
}
