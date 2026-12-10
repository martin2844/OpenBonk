package com.megabonk.launcher;

import android.app.AlertDialog;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.text.InputType;
import android.view.View;
import android.widget.*;
import org.json.*;

/** Touch and D-pad accessible editor. Edits are drafts until Save succeeds. */
final class LauncherControllerPanel {
    private final SplitDataLauncher a;
    private final boolean es;
    private JSONObject settings;
    private final LinearLayout panel;
    private TextView status;
    private final int ink = Color.rgb(238,231,244);
    private final String[] actions;
    static View create(SplitDataLauncher a, boolean es) { return new LauncherControllerPanel(a, es).panel; }
    private LauncherControllerPanel(SplitDataLauncher activity, boolean spanish) {
        a=activity; es=spanish; panel=column();
        actions=es ? new String[]{"Ninguna","Saltar","Saltar (ignorar saltos extra)","Usar","Deslizar","Apuntar","Mapa","Correr por paredes","Reinicio rápido"}
            : new String[]{"None","Jump","Jump (Ignore Extra Jumps)","Interact","Slide","Aim","Map overlay","Wallrun","Quick reset"};
        try { settings=LauncherControllerRules.load(a); render(); }
        catch(Exception e) { panel.addView(text(es ? "No se pudo leer la configuración del mando. No se modificó el archivo." : "Could not read controller settings. The file was left unchanged.")); }
    }
    private LinearLayout column() { LinearLayout l=new LinearLayout(a); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private TextView text(String s) { TextView t=new TextView(a);t.setText(s);t.setTextColor(ink);t.setTextSize(13);t.setPadding(0,a.dp(5),0,a.dp(5));return t; }
    private Button button(String s,Runnable run) { Button b=new Button(a);b.setText(s);a.styleButton(b,false);b.setOnClickListener(v->run.run());return b; }
    private CheckBox check(String s,boolean value) { CheckBox c=new CheckBox(a);c.setText(s);c.setTextSize(13);c.setTextColor(ink);c.setButtonTintList(ColorStateList.valueOf(ink));c.setChecked(value);return c; }
    private String tr(String en,String spanish) { return es ? spanish : en; }
    private void render() {
        panel.removeAllViews();a.divider(panel,10);panel.addView(a.cardTitle(tr("Controller tap / hold","Pulsar / mantener en el mando")));
        panel.addView(text(tr("Give a button separate normal and hold actions. Rules apply during gameplay only; other buttons keep their in-game bindings.","Asigná acciones distintas al pulsar y mantener. Solo se aplican durante la partida; los demás botones conservan sus asignaciones.")));
        CheckBox master=check(tr("Enable custom button rules","Activar reglas de botones"),settings.optBoolean("enabled"));panel.addView(master);
        master.setOnCheckedChangeListener((v,on)->{
            try { JSONObject draft=new JSONObject(settings.toString());draft.put("enabled",on);LauncherControllerRules.save(a,draft);settings=draft;saved(); }
            catch(Exception e) { master.setOnCheckedChangeListener(null);master.setChecked(settings.optBoolean("enabled"));render();status.setText(tr("Could not save changes.","No se pudieron guardar los cambios.")); }
        });
        for(int i=0;i<8;i++) {
            final int index=i;
            JSONObject r=find(i);String summary=r==null||!r.optBoolean("enabled")?tr("In-game binding","Asignación del juego"):
                actions[r.optInt("tapAction")]+" / "+actions[r.optInt("holdAction")];
            panel.addView(button(LauncherControllerRules.BUTTONS[i]+" — "+summary,()->edit(index)),a.buttonParams());
        }
        status=text(tr("Saved rules apply on the next launch or return to the game. Button labels use Xbox names; Android mappings may vary by controller.","Las reglas se aplican al iniciar o volver al juego. Las etiquetas usan nombres Xbox; Android puede variar según el mando."));panel.addView(status);
    }
    private JSONObject find(int button) {
        JSONArray rules=settings.optJSONArray("rules");
        for(int i=0;i<rules.length();i++)if(rules.optJSONObject(i).optInt("button")==button)return rules.optJSONObject(i);
        return null;
    }
    private void saved() { status.setText(tr("Saved. Applies when you return to the game.","Guardado. Se aplicará al volver al juego.")); }
    private Button actionPicker(LinearLayout form,String label,int[] value) {
        final Button[] b=new Button[1];b[0]=button(label+": "+actions[value[0]],()->{
            AlertDialog dialog=new AlertDialog.Builder(a).setTitle(label).setSingleChoiceItems(actions,value[0],(d,which)->{
                value[0]=which;b[0].setText(label+": "+actions[which]);d.dismiss();
            }).setNegativeButton(tr("Cancel","Cancelar"),null).create();a.showDialog(dialog);
        });form.addView(b[0],a.buttonParams());return b[0];
    }
    private EditText number(LinearLayout form,String label,int value) {
        LinearLayout row=new LinearLayout(a);TextView title=text(label);row.addView(title,new LinearLayout.LayoutParams(0,-2,1));
        EditText edit=new EditText(a);edit.setSingleLine(true);edit.setTextColor(ink);edit.setInputType(InputType.TYPE_CLASS_NUMBER);edit.setText(String.valueOf(value));edit.setContentDescription(label);
        row.addView(edit,new LinearLayout.LayoutParams(a.dp(90),-2));form.addView(row);return edit;
    }
    private void edit(int button) {
        try {
            JSONObject old=find(button);JSONObject r=old==null?LauncherControllerRules.rule(button):new JSONObject(old.toString());
            LinearLayout form=column();form.setPadding(a.dp(18),0,a.dp(18),a.dp(8));
            CheckBox enabled=check(tr("Use custom rule for this button","Usar regla para este botón"),r.getBoolean("enabled"));form.addView(enabled);
            form.addView(text(tr("An enabled rule replaces this button's normal gameplay binding. Menu controls are unchanged.","Una regla activa reemplaza la asignación de este botón durante la partida. Los menús no cambian.")));
            int[] tap={r.getInt("tapAction")},hold={r.getInt("holdAction")};
            actionPicker(form,tr("Normal action","Acción normal"),tap);
            CheckBox onPress=check(tr("Start normal action on press (off: short release only)","Iniciar al pulsar (desactivado: solo al soltar una pulsación corta)"),r.getBoolean("tapOnPress"));form.addView(onPress);
            CheckBox keep=check(tr("Keep normal action active during a long hold","Mantener la acción normal durante una pulsación larga"),r.getBoolean("keepTapOnHold"));form.addView(keep);keep.setEnabled(onPress.isChecked());
            onPress.setOnCheckedChangeListener((v,on)->keep.setEnabled(on));
            actionPicker(form,tr("Hold action","Acción al mantener"),hold);
            EditText delay=number(form,tr("Hold delay (100–3000 ms)","Espera al mantener (100–3000 ms)"),r.getInt("holdDelayMs"));
            CheckBox repeat=check(tr("Repeat the hold action (turbo)","Repetir la acción al mantener (turbo)"),r.getBoolean("repeat"));form.addView(repeat);
            EditText duration=number(form,tr("Each press lasts (1–2000 ms)","Duración de cada pulsación (1–2000 ms)"),r.getInt("pressMs"));
            EditText gap=number(form,tr("Gap between presses (20–2000 ms)","Pausa entre pulsaciones (20–2000 ms)"),r.getInt("repeatGapMs"));
            duration.setEnabled(repeat.isChecked());gap.setEnabled(repeat.isChecked());repeat.setOnCheckedChangeListener((v,on)->{duration.setEnabled(on);gap.setEnabled(on);});
            form.addView(text(tr("Repeat timing follows game frames. Releasing the button, opening menus, losing focus or disconnecting stops the rule. Jump actions stay separate; no keyboard keys are simulated.","La repetición sigue los cuadros del juego. Soltar, abrir menús, perder el foco o desconectar detiene la regla. Los saltos son acciones separadas; no se simulan teclas.")));
            TextView error=text("");form.addView(error);ScrollView scroll=new ScrollView(a);scroll.setFillViewport(true);scroll.addView(form);
            AlertDialog dialog=new AlertDialog.Builder(a).setTitle(LauncherControllerRules.BUTTONS[button]+tr(" button rule",": regla del botón")).setView(scroll)
                .setNegativeButton(tr("Cancel","Cancelar"),null).setPositiveButton(tr("Save","Guardar"),null).create();
            a.showDialog(dialog);
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v->{
                try {
                    r.put("enabled",enabled.isChecked()).put("tapAction",tap[0]).put("holdAction",hold[0]).put("tapOnPress",onPress.isChecked()).put("keepTapOnHold",keep.isChecked())
                        .put("holdDelayMs",Integer.parseInt(delay.getText().toString())).put("repeat",repeat.isChecked())
                        .put("pressMs",Integer.parseInt(duration.getText().toString())).put("repeatGapMs",Integer.parseInt(gap.getText().toString()));
                    JSONObject draft=new JSONObject(settings.toString());JSONArray rules=new JSONArray();
                    for(int i=0;i<draft.getJSONArray("rules").length();i++){JSONObject item=draft.getJSONArray("rules").getJSONObject(i);if(item.getInt("button")!=button)rules.put(item);}
                    rules.put(r);draft.put("rules",rules);LauncherControllerRules.validate(draft);LauncherControllerRules.save(a,draft);settings=draft;dialog.dismiss();render();saved();
                    if(!settings.optBoolean("enabled")&&enabled.isChecked())status.setText(tr("Rule saved. Turn on Enable custom button rules to use it.","Regla guardada. Activá las reglas de botones para usarla."));
                }catch(NumberFormatException|JSONException e){error.setText(tr("Enter whole numbers within the ranges shown. Nothing was saved.","Ingresá números enteros dentro de los límites indicados. No se guardó nada."));scroll.smoothScrollTo(0,form.getHeight());}
                catch(Exception e){error.setText(tr("Could not save changes. Try again.","No se pudieron guardar los cambios. Intentá de nuevo."));}
            });
        }catch(Exception e){status.setText(tr("Could not open this rule.","No se pudo abrir esta regla."));}
    }
}
