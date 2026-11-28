using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

// Real game/controller/audio and real Firebase emulators. Fault injection only
// drops a response after commit, or temporarily simulates a disconnected network.
public static class researchIntegrationChecks
{
    public static string result="not run";
    private static readonly List<string> checks=new List<string>();
    private static cloudAccount account=>cloudAccount.instance;
    private static gameManager game=>gameManager.instance;
    private static bool offline,loseResearchAck;
    private static long status;
    private static string body;
    private static int lostAcks;
    private const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static object field(object o,string name)=>o.GetType().GetField(name,flags).GetValue(o);
    private static void set(object o,string name,object value)=>o.GetType().GetField(name,flags).SetValue(o,value);
    private static object invoke(object o,string name,params object[] args)=>o.GetType().GetMethod(name,flags).Invoke(o,args);
    private static string player=>"players/"+(string)field(account,"userId");
    private const string database="http://127.0.0.1:8080/v1/projects/demo-comet-catcher/databases/(default)/documents/";
    private static void ensure(bool ok,string label)
    {if(!ok){result="FAILED: "+label;throw new Exception(result);}checks.Add(label);}
    private static IEnumerator until(Func<bool> done,string label,float seconds=30)
    {double end=Time.realtimeSinceStartupAsDouble+seconds;while(!done()){ensure(Time.realtimeSinceStartupAsDouble<end,"timeout: "+label);yield return null;}}
    private static IEnumerator idle(){yield return until(()=>!account.busy&&!account.saving,"account request");yield return null;yield return null;}
    private static IEnumerator transport(string url,string method,string json,string token,Action<long,string> done)
    {
        if(!url.StartsWith("http://127.0.0.1:"))throw new Exception("Emulator-only test.");
        if(offline){yield return null;done(0,"");yield break;}
        using(var web=new UnityWebRequest(url,method)) {
            web.downloadHandler=new DownloadHandlerBuffer();
            if(json!=null){web.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));web.SetRequestHeader("Content-Type",url.Contains("securetoken")?"application/x-www-form-urlencoded":"application/json");}
            if(token!=null)web.SetRequestHeader("Authorization","Bearer "+token);
            yield return web.SendWebRequest();
            if(loseResearchAck && url.EndsWith(":commit") && json.Contains("/trials/") && web.responseCode==200) {
                loseResearchAck=false;lostAcks++;done(0,"");
            } else done(web.responseCode,web.downloadHandler.text);
        }
    }
    private static IEnumerator read(string path)
    {yield return transport(database+path,"GET",null,(string)field(account,"accessToken"),(s,b)=>{status=s;body=b;});ensure(status==200,"database read confirmed");}
    private static JObject values(string response)
    {return (JObject)typeof(cloudAccount).GetMethod("decodeFields",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{JObject.Parse(response)["fields"]});}
    private static IEnumerator list(string path,Action<int> done)
    {yield return read(path);done((JObject.Parse(body)["documents"] as JArray)?.Count??0);}
    private static IEnumerator keys(params Key[] held)
    {InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(held));yield return null;yield return null;}
    private static IEnumerator newAccount(bool agrees,Action<string,string> credentials)
    {
        string email="research-"+Guid.NewGuid().ToString("N")+"@example.test",password="Test-only-"+Guid.NewGuid().ToString("N");
        const string auth="http://127.0.0.1:9099/identitytoolkit.googleapis.com/v1/accounts:";
        yield return transport(auth+"signUp?key=test-key","POST",new JObject{{"email",email},{"password",password},{"returnSecureToken",true}}.ToString(),null,(s,b)=>{status=s;body=b;});
        ensure(status==200,"local test identity created");string id=(string)JObject.Parse(body)["localId"];
        yield return transport(auth+"update?key=test-key","POST",new JObject{{"localId",id},{"emailVerified",true}}.ToString(),"owner",(s,b)=>status=s);
        ensure(status==200,"emulator test mailbox verified");
        account.logIn(email,password);yield return idle();ensure(account.signedIn,"real Firebase login accepted");
        bool saved=false;
        account.chooseUsername("Research_" + Guid.NewGuid().ToString("N").Substring(0,10), (ok, error) => saved=ok);
        yield return idle();ensure(saved,"unique test username saved");
        account.saveConsent(new consentSubmission {requestId=Guid.NewGuid().ToString(),formVersion=researchConsentState.formVersion,
            decision=agrees?"adultAgreed":"declined",adultAgreement=agrees,participantName=agrees?"Local research test":"",consentDate=agrees?"2026-11-13":"",reminders=agrees?"no":"notSpecified"},ok=>saved=ok);
        yield return idle();ensure(saved,"consent confirmed by server");
        account.completeTutorial(ok=>saved=ok);yield return idle();ensure(saved,"fixture onboarding confirmed");
        account.enterPlay();yield return idle();yield return new WaitForSecondsRealtime(.1f);credentials(email,password);
    }
    private static IEnumerator start(int standardLevel=-1)
    {
        // Instruction presentation has its own integration checks. Keep this
        // recording fixture uninterrupted while exercising the same saved group.
        bool ready=false;
        account.prepareInstructions(ok=>ready=ok);yield return idle();ensure(ready,"instruction assignment confirmed");
        account.acknowledgeInstructions(ok=>ready=ok);yield return idle();ensure(ready,"instruction fixture acknowledged");
        game.instructionReminderInterval=100000;
        // Short runtime-only conditions; no serialized presets or scenes change.
        gameSettings.instance.isCustomMode=standardLevel<0;
        gameSettings.instance.level=standardLevel<0?0:standardLevel;
        gameSettings.instance.customPreset=new gameSettings.levelPreset {notesPerSequence=3,noteDuration=.4f,pauseBetweenNotes=.15f,
            octaveShifts=new[]{-1,0,1},predictionWindow=1,cometSpawnDelay=1.5f,pauseBetweenRounds=.25f,cometSpeed=2};
        yield return keys();
        account.requestStart(()=>invoke(game,"beginGame"));yield return idle();
        ensure(game.isGameActive,"actual gameplay begins with a confirmed cloud session");
        yield return new WaitForSecondsRealtime(.12f);
    }

    private static IEnumerator levelCap()
    {
        yield return start(0);
        string path=player+"/sessions/"+account.activeSessionId;
        int advances=0,rounds=0;
        Action advanced=()=>advances++;
        game.onLevelAdvanced+=advanced;
        try
        {
            // Real first predictions cross every boundary. At Level 4, complete
            // the eight-answer streak and another round without creating Level 5.
            int[] streaks={1,3,5,9};
            for(int level=0;level<streaks.Length;level++)
            {
                for(int i=0;i<streaks[level];i++)
                {
                    yield return until(()=>game.roundState==gameManager.roundStateType.prediction,"level-cap trial",15);
                    ensure(gameSettings.instance.level==level,"correct starting level for each streak");
                    float previousAura=game.aura;
                    int target=(int)field(game,"currentQuadrant");
                    if(level==3 && i==0)loseResearchAck=true;
                    yield return keys(controlLayout.key(target,controlLayout.leftHanded),Key.F);
                    yield return keys();
                    ensure(game.roundState==gameManager.roundStateType.resolved,"real prediction resolves level-cap trial");
                    ensure(game.aura-previousAura>=150f && game.aura-previousAura<=300f,"Aura rewards continue at every level");
                    int expected=level<3 && i==streaks[level]-1?level+1:level;
                    ensure(gameSettings.instance.level==expected,"progression stops at index 3 without demotion");
                    rounds++;
                }
            }
        }
        finally { game.onLevelAdvanced-=advanced; }

        account.capture(false);account.retrySave();yield return idle();
        ensure(advances==3 && !account.hasPendingSave && lostAcks==1,"three level-ups and safe retry at the cap");
        yield return read(path);
        ensure((int)values(body)["highestLevel"]==3 && (int)values(body)["score"]==Mathf.RoundToInt(game.aura),"Level 4 checkpoint and actual Aura confirmed by database");
        int count=0;yield return list(path+"/trials",n=>count=n);
        ensure(count==rounds,"level-cap retries create no duplicate trials");
        yield return read(path+"/trials/"+(rounds-1));
        ensure((int)values(body)["level"]==3 && (string)values(body)["resolution"]=="Predicted","trial after full Level 4 streak saves successfully");
        account.refreshProgress();yield return idle();
        ensure(account.progress.highestLevel==3,"account refresh retrieves Level 4");
        account.requestConsent();yield return idle();account.enterPlay();yield return idle();

        // Old out-of-range runtime settings must be corrected before recording.
        yield return start(12);
        ensure(gameSettings.instance.level==3 && ((researchTrialRecord)field(game.research,"trial")).level==3,"stale starting level is capped before the first research record");
        string timeoutPath=player+"/sessions/"+account.activeSessionId;
        float before=game.aura;
        Time.timeScale=0;
        yield return new WaitForSecondsRealtime(gameSettings.instance.getCurrentPreset().predictionWindow+.1f);
        ensure(game.aura==before && game.roundState==gameManager.roundStateType.prediction,"paused prediction window cannot charge a timeout penalty");
        Time.timeScale=1;
        yield return until(()=>(float)field(game,"cometSpawnTime")>=0,"Level 4 timeout",10);
        ensure(game.aura==before-50f,"natural timeout deducts exactly 50 Aura");
        invoke(game,"applyPredictionPenalty");
        ensure(game.aura==before-50f,"repeated timeout penalty request is ignored");
        int lane=(int)field(game,"currentQuadrant");
        yield return keys(controlLayout.key(lane,controlLayout.leftHanded),Key.F);
        yield return until(()=>game.roundState==gameManager.roundStateType.resolved,"timeout beam recovery",15);
        yield return keys();
        ensure(game.aura>=before-25f && game.aura<=before,"timeout recovery retains the 25-50 Aura reward");
        ensure(gameSettings.instance.level==3,"timeout and recovery do not demote Level 4");
        account.capture(false);account.retrySave();yield return idle();
        yield return read(timeoutPath+"/trials/0");var timeout=values(body);
        ensure((int)timeout["level"]==3 && timeout["firstDecision"].Type==JTokenType.Null && timeout["secondDecision"].Type==JTokenType.Null &&
            (string)timeout["predictionStatus"]=="notAttempted" && (string)timeout["resolution"]=="Destroyed","timeout recovery saves without invented research decisions");
        yield return read(timeoutPath);
        ensure((int)values(body)["score"]==Mathf.RoundToInt(game.aura),"database confirms timeout deduction and recovery reward");
        account.requestConsent();yield return idle();account.enterPlay();yield return idle();
        lostAcks=0;
    }
    public static void run()
    {
        if(!Application.isPlaying || account.signedIn)throw new Exception("Use a signed-out Play session.");
        result="running";checks.Clear();offline=false;lostAcks=0;
        cloudAccount.firebaseEmulator=true;cloudAccount.testTransport=transport;cloudAccount.testApiTransport=null;
        account.StartCoroutine(check());
    }
    private static IEnumerator check()
    {
        string email=null,password=null;yield return newAccount(true,(e,p)=>{email=e;password=p;});
        yield return levelCap();
        yield return start();string run=account.activeSessionId,path=player+"/sessions/"+run;
        int target=(int)field(game,"currentQuadrant"),wrong=(target+1)%4;
        yield return keys(controlLayout.key(wrong,controlLayout.leftHanded),Key.F);
        yield return new WaitForSecondsRealtime(.3f);
        ensure(game.aura==-50f,"wrong prediction still costs 50 Aura only once");
        var recording=(researchTrialRecord)field(game.research,"trial");
        ensure(recording.firstDecision!=null && recording.firstDecision.quadrant==wrong,"accepted real wrong shot records first decision");
        ensure(recording.secondDecision==null,"charging in initial wrong lane does not create a second guess");
        yield return keys(controlLayout.key(target,controlLayout.leftHanded),Key.F);
        yield return new WaitForSecondsRealtime(.25f);
        ensure(recording.secondDecision!=null && recording.secondDecision.quadrant==target,"explicit lane switch plus charge start records second guess");
        double secondTime=recording.secondDecision.atMs;
        yield return keys(controlLayout.key((target+2)%4,controlLayout.leftHanded),Key.F);
        yield return new WaitForSecondsRealtime(.25f);
        ensure(recording.secondGuessRevised && recording.secondDecision.quadrant==target && recording.secondDecision.atMs==secondTime,
            "later pre-spawn charge flags a revision without replacing the original second decision");
        yield return keys();Time.timeScale=0;yield return null;yield return null;
        double before=(double)invoke(game.research,"now");yield return new WaitForSecondsRealtime(.4f);
        double after=(double)invoke(game.research,"now");ensure(after-before<2,"research clock excludes deliberate pause");Time.timeScale=1;
        yield return until(()=>(float)field(game,"cometSpawnTime")>=0,"comet emergence",10);
        yield return keys(controlLayout.key(target,controlLayout.leftHanded),Key.F);
        yield return until(()=>game.roundState==gameManager.roundStateType.resolved,"actual charging-beam destruction",15);
        yield return keys();
        ensure(recording.resolution=="Destroyed" && recording.secondDecision.atMs==secondTime,"post-spawn recovery preserves the first pre-reveal second guess");
        yield return until(()=>game.roundState==gameManager.roundStateType.prediction,"next trial",15);
        yield return new WaitForSecondsRealtime(.1f);target=(int)field(game,"currentQuadrant");
        loseResearchAck=true;
        yield return keys(controlLayout.key(target,controlLayout.leftHanded),Key.F);yield return keys();
        yield return until(()=>lostAcks>0,"lost acknowledgement",10);
        account.retrySave();yield return idle();
        ensure(!account.hasPendingSave,"retry confirms real committed trial and notes");
        yield return read(path+"/trials/0");var first=values(body);
        ensure((string)first["settings"]["backupWeapon"]=="chargingBeam-v1" &&
            (float)first["settings"]["fullChargeSeconds"]==1f && (float)first["settings"]["beamLength"]==10.5f,
            "database confirms the actual beam and charge settings");
        ensure((bool)first["secondGuessRevised"] && (int)first["secondDecision"]["quadrant"]==recording.secondDecision.quadrant,
            "database keeps the first second guess and the later-revision flag");
        ensure((bool)first["wasPaused"] && first["secondDecision"]["atMs"].Type!=JTokenType.Null,"stored pause flag and millisecond second-decision time");
        ensure((double)first["secondDecision"]["atMs"]<(double)first["cometSpawnedAtMs"],"second guess precedes actual emergence");
        yield return read(path+"/trials/0/notes/0");var tone=values(body);
        ensure((double)tone["requestedFrequencyHz"]>0 && (double)tone["startedAtMs"]>=0 && first["octaveShift"].Type==JTokenType.Integer,"actual calibrated playback saves pitch, octave, gain and onset");
        yield return read(path+"/trials/1");var correct=values(body);
        ensure((string)correct["resolution"]=="Predicted" && correct["secondDecision"].Type==JTokenType.Null && (int)correct["noteCount"]==1,"correct early prediction stores only initiated tone and null absent decision");
        int count=0;yield return list(path+"/trials/1/notes",n=>count=n);ensure(count==1,"lost acknowledgement did not duplicate notes");
        System.IO.Directory.CreateDirectory("Temp/ResearchChecks");System.IO.File.WriteAllText("Temp/ResearchChecks/trial-example.json",first.ToString());

        // Queue a completed result offline, then simulate an abrupt client reload:
        // no logout/exit flush is allowed to rescue the request for this check.
        yield return until(()=>game.roundState==gameManager.roundStateType.prediction,"third trial",15);offline=true;
        target=(int)field(game,"currentQuadrant");yield return keys(controlLayout.key(target,controlLayout.leftHanded),Key.F);yield return keys();
        yield return idle();ensure(account.hasPendingSave,"network failure retains pending research");
        string key=(string)typeof(cloudAccount).GetProperty("outboxKey",flags).GetValue(account);
        ensure(PlayerPrefs.HasKey(key),"pending records persisted under authenticated account key");
        string backup=PlayerPrefs.GetString(key);ensure(!backup.Contains(password)&&!backup.Contains(email),"local backup contains no password or email");
        set(account,"<activeSessionId>k__BackingField",null);
        foreach(string name in new[]{"accessToken","refreshToken","userId","ownerId","pending","latest"})set(account,name,null);
        ((Queue<string>)field(account,"researchQueue")).Clear();set(account,"researchAllowedForRun",false);set(account,"profileLoaded",false);
        Time.timeScale=1;SceneManager.LoadScene(cloudAccount.accountScene);yield return null;yield return null;offline=false;
        ensure(PlayerPrefs.GetString(key)==backup,"simulated reload keeps exact retry payloads on disk");

        yield return newAccount(false,(e,p)=>{});
        ensure(!account.hasPendingSave && PlayerPrefs.GetString(key)==backup,"different account cannot adopt or clear original pending research");
        yield return start();string declinedPath=player+"/sessions/"+account.activeSessionId;
        ensure(game.research==null && !account.canRecordResearch,"declining player never starts the research recorder");
        yield return until(()=>!game.isGameActive,"natural timeout and collision",30);
        account.retrySave();yield return idle();
        yield return list(declinedPath+"/trials",n=>count=n);ensure(count==0,"declining player stores no trials or tones");
        yield return read(declinedPath);var declined=values(body);
        ensure((bool)declined["completed"] && (long)declined["startedAtUnixMs"]>0 && (long)declined["endedAtUnixMs"]>=(long)declined["startedAtUnixMs"],"declining player still saves progress and run start/end");
        account.logOut();yield return idle();
        account.logIn(email,password);yield return idle();
        ensure(account.signedIn && !account.hasPendingSave && !PlayerPrefs.HasKey(key),"same-account login restores and acknowledges durable pending writes");
        yield return read(path+"/trials/2");ensure((string)values(body)["resolution"]=="Predicted","offline completed trial survives simulated client reload");
        yield return list(path+"/trials/2/notes",n=>count=n);ensure(count==1,"restored retries preserve one copy of each tone");

        yield return start();string timeoutPath=player+"/sessions/"+account.activeSessionId;
        yield return until(()=>!game.isGameActive,"consented timeout/collision",30);account.retrySave();yield return idle();
        yield return read(timeoutPath);
        ensure((int)values(body)["score"]==-150,"timeout and impact save their separate 50 and 100 Aura penalties");
        yield return read(timeoutPath+"/trials/0");var timeout=values(body);
        ensure((string)timeout["resolution"]=="Hit" && timeout["firstDecision"].Type==JTokenType.Null &&
            timeout["secondDecision"].Type==JTokenType.Null && (string)timeout["predictionStatus"]=="notAttempted","actual no-response collision saves null decisions and spawn time");
        account.enterPlay();yield return idle();yield return start();string radiationPath=player+"/sessions/"+account.activeSessionId;
        yield return until(()=>(float)field(game,"cometSpawnTime")>=0,"radiation fixture emergence",10);
        game.currentHealth=.05f; // Test-only low-health fixture; the normal radiation component ends the run.
        yield return until(()=>!game.isGameActive,"radiation death",10);account.retrySave();yield return idle();
        yield return read(radiationPath+"/trials/0");ensure((string)values(body)["resolution"]=="RadiationDeath","actual radiation death records the otherwise-unresolved trial");
        yield return read(radiationPath);ensure((string)values(body)["endReason"]=="radiationDeath","session distinguishes radiation death from direct impact");
        account.enterPlay();yield return idle();
        yield return start();string exitedPath=player+"/sessions/"+account.activeSessionId;
        account.requestConsent();yield return idle();
        yield return read(exitedPath+"/trials/0");var exited=values(body);
        ensure((string)exited["resolution"]=="Interrupted" && (string)exited["interruptionReason"]=="consentReview","deliberate scene exit records unfinished trial without a fabricated answer");
        ensure(exited["firstDecision"].Type==JTokenType.Null,"unfinished trial retains null absent decision");
        account.requestTutorial();yield return idle();yield return new WaitForSecondsRealtime(.2f);
        ensure(SceneManager.GetActiveScene().name==cloudAccount.tutorialScene && account.activeSessionId==null && !account.hasPendingSave,"tutorial replay produces no session or research writes");
        account.logOut();yield return idle();
        cloudAccount.testTransport=null;cloudAccount.firebaseEmulator=false;email=password=null;
        result="PASS "+checks.Where(c=>!c.StartsWith("timeout:")).Distinct().Count()+" checks\n"+
            string.Join("\n",checks.Where(c=>!c.StartsWith("timeout:")).Distinct());
        System.IO.File.WriteAllText("Temp/ResearchChecks/results.txt",result);Debug.Log(result);
    }
}
