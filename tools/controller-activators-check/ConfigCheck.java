package com.megabonk.launcher;
import org.json.*;
public final class ConfigCheck {
    static int checks;
    static void valid(JSONObject value) throws Exception { LauncherControllerRules.validate(value); checks++; }
    static void invalid(JSONObject value) throws Exception { try { LauncherControllerRules.validate(value);throw new AssertionError("Accepted invalid settings: "+value); } catch(JSONException expected){ checks++; } }
    public static void main(String[] args) throws Exception {
        valid(LauncherControllerRules.defaults());
        JSONObject rule=LauncherControllerRules.rule(5), settings=LauncherControllerRules.defaults().put("enabled",true).put("rules",new JSONArray().put(rule));
        valid(settings); valid(new JSONObject(settings.toString()));
        invalid(new JSONObject(settings.toString()).put("version",2));
        invalid(new JSONObject(settings.toString()).put("enabled","true"));
        invalid(new JSONObject(settings.toString()).put("rules",new JSONArray().put(rule).put(rule)));
        for(String key:new String[]{"button","tapAction","holdAction","holdDelayMs","pressMs","repeatGapMs"}) {
            JSONObject copy=new JSONObject(settings.toString());copy.getJSONArray("rules").getJSONObject(0).put(key,-1);invalid(copy);
            copy=new JSONObject(settings.toString());copy.getJSONArray("rules").getJSONObject(0).put(key,1.5);invalid(copy);
        }
        JSONObject copy=new JSONObject(settings.toString());copy.getJSONArray("rules").getJSONObject(0).put("repeatGapMs",19);invalid(copy);
        copy=new JSONObject(settings.toString());copy.getJSONArray("rules").getJSONObject(0).remove("repeat");invalid(copy);
        System.out.println("PASS launcher controller configuration: "+checks+" assertions");
    }
}
