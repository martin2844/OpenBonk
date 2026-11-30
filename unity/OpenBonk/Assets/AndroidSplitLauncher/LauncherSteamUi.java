package com.megabonk.launcher;

import android.app.AlertDialog;
import android.graphics.Bitmap;
import android.graphics.Color;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import com.google.zxing.BarcodeFormat;
import com.google.zxing.EncodeHintType;
import com.google.zxing.WriterException;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;
import java.io.IOException;
import java.text.DateFormat;
import java.util.Date;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.CancellationException;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;

/** The launcher's optional Steam section: sign-in, game download and Steam Cloud sync. */
final class LauncherSteamUi {
    // Same palette as SplitDataLauncher.
    private static final int INK = 0xfffaf2ff, MUTED = 0xffcbbbd4, LIME = 0xffd5f55f;

    private final SplitDataLauncher activity;
    private final boolean es;
    private TextView status;
    private Button signIn, download, signOut;
    private CheckBox cloud;
    private boolean dataReady, enabled = true;
    private AlertDialog codeDialog;

    LauncherSteamUi(SplitDataLauncher activity, boolean es) { this.activity = activity; this.es = es; }

    private String t(String spanish, String english) { return es ? spanish : english; }

    View create() {
        LinearLayout panel = new LinearLayout(activity);
        panel.setOrientation(LinearLayout.VERTICAL);
        status = activity.uiText("", 12, MUTED);
        panel.addView(status);
        signIn = new Button(activity); signIn.setText(t("Iniciar sesión con Steam", "Sign in with Steam"));
        activity.styleButton(signIn, false); signIn.setOnClickListener(v -> showQrSignIn());
        panel.addView(signIn, activity.buttonParams());
        download = new Button(activity); download.setText(t("Descargar Megabonk desde Steam", "Download Megabonk from Steam"));
        activity.styleButton(download, true); download.setOnClickListener(v -> activity.startSteamDownload());
        panel.addView(download, activity.buttonParams());
        cloud = new CheckBox(activity); cloud.setText(t("Sincronizar partidas con Steam Cloud", "Sync saves with Steam Cloud"));
        cloud.setTextColor(INK); cloud.setTextSize(13);
        cloud.setButtonTintList(android.content.res.ColorStateList.valueOf(Color.rgb(238, 231, 244)));
        cloud.setOnCheckedChangeListener((button, on) -> {
            if (on == LauncherSteamAccount.cloudEnabled(activity)) return;
            LauncherSteamAccount.setCloudEnabled(activity, on);
            if (!on) LauncherSteamSyncJob.cancel(activity);
        });
        panel.addView(cloud);
        signOut = new Button(activity); signOut.setText(t("Cerrar sesión de Steam", "Sign out of Steam"));
        activity.styleButton(signOut, false); signOut.setOnClickListener(v -> confirmSignOut());
        panel.addView(signOut, activity.buttonParams());
        refresh();
        return panel;
    }

    void setDataReady(boolean ready) { dataReady = ready; refresh(); }
    void setEnabled(boolean value) { enabled = value; refresh(); }

    void refresh() {
        if (status == null) return;
        String name = LauncherSteamAccount.displayName(activity);
        boolean signedIn = name != null && LauncherSteamAccount.signedIn(activity);
        String text = signedIn ? t("Steam: sesión iniciada como ", "Steam: signed in as ") + name
            : t("Opcional: con tu cuenta de Steam, OpenBonk baja el juego y sincroniza tus partidas.",
                "Optional: with your Steam account, OpenBonk downloads the game and syncs your saves.");
        if (signedIn && LauncherSteamAccount.cloudEnabled(activity)) {
            java.util.List<String> mods = LauncherModState.enabledProgressMods(activity);
            if (!mods.isEmpty()) text += t("\nSteam Cloud no sube tu progreso mientras estén activados: ",
                "\nSteam Cloud will not upload your progress while these are on: ") + String.join(", ", mods);
        }
        status.setText(text);
        signIn.setVisibility(signedIn ? View.GONE : View.VISIBLE);
        download.setVisibility(signedIn && !dataReady ? View.VISIBLE : View.GONE);
        cloud.setVisibility(signedIn ? View.VISIBLE : View.GONE);
        cloud.setChecked(LauncherSteamAccount.cloudEnabled(activity));
        signOut.setVisibility(signedIn ? View.VISIBLE : View.GONE);
        for (View view : new View[]{ signIn, download, cloud, signOut }) view.setEnabled(enabled);
    }

    // ---- Sign-in ----

    private void showQrSignIn() {
        AtomicBoolean cancelled = new AtomicBoolean();
        // Landscape phones are short: put the code beside the instructions.
        boolean wide = activity.getResources().getConfiguration().orientation == android.content.res.Configuration.ORIENTATION_LANDSCAPE;
        LinearLayout body = new LinearLayout(activity);
        body.setOrientation(wide ? LinearLayout.HORIZONTAL : LinearLayout.VERTICAL);
        body.setGravity(wide ? Gravity.CENTER_VERTICAL : Gravity.CENTER_HORIZONTAL);
        body.setPadding(activity.dp(20), activity.dp(8), activity.dp(20), 0);
        ImageView qr = new ImageView(activity);
        qr.setBackgroundColor(Color.WHITE);
        int size = activity.dp(wide ? 170 : 220);
        body.addView(qr, new LinearLayout.LayoutParams(size, size));
        LinearLayout texts = new LinearLayout(activity);
        texts.setOrientation(LinearLayout.VERTICAL);
        texts.setPadding(wide ? activity.dp(18) : 0, wide ? 0 : activity.dp(10), 0, 0);
        texts.addView(activity.uiText(t("En otro teléfono, abrí la app de Steam, tocá el escudo de Steam Guard y escaneá este código.",
            "On another phone, open the Steam app, tap the Steam Guard shield and scan this code."), 13, MUTED));
        TextView state = activity.uiText(t("Conectando con Steam…", "Connecting to Steam…"), 12, MUTED);
        state.setPadding(0, activity.dp(8), 0, 0);
        texts.addView(state);
        body.addView(texts, new LinearLayout.LayoutParams(wide ? 0 : -1, -2, wide ? 1f : 0f));
        AlertDialog dialog = new AlertDialog.Builder(activity).setTitle(t("Iniciar sesión con Steam", "Sign in with Steam"))
            .setView(scroll(body))
            .setNeutralButton(t("Usar usuario y contraseña", "Use account and password"), (d, w) -> { cancelled.set(true); showPasswordSignIn(); })
            .setNegativeButton(t("Cancelar", "Cancel"), (d, w) -> cancelled.set(true))
            .create();
        dialog.setOnDismissListener(d -> cancelled.set(true));
        activity.showDialog(dialog);
        new Thread(() -> {
            try {
                LauncherSteamAuth.Result result = LauncherSteamAuth.signInWithQr(activity, new LauncherSteamAuth.Listener() {
                    @Override public void showQr(String url) {
                        Bitmap bitmap = qrBitmap(url, size);
                        activity.runOnUiThread(() -> {
                            if (bitmap != null) qr.setImageBitmap(bitmap);
                            state.setText(t("Esperando que apruebes el inicio de sesión…", "Waiting for you to approve the sign-in…"));
                        });
                    }
                    @Override public CompletableFuture<String> askCode(String emailHint, boolean canApprove, boolean previousWrong) {
                        CompletableFuture<String> none = new CompletableFuture<>(); none.cancel(true); return none;
                    }
                    @Override public void codeNotNeeded() { }
                }, cancelled);
                activity.runOnUiThread(() -> { dialog.dismiss(); signedIn(result); });
            } catch (CancellationException e) {
                // Closed by the player.
            } catch (IOException | RuntimeException e) {
                android.util.Log.w("OpenBonk", "Steam QR sign-in failed", e);
                if (!cancelled.get()) activity.runOnUiThread(() -> state.setText(t("No se pudo iniciar sesión: ", "Could not sign in: ") + reason(e)));
            }
        }, "openbonk-steam-qr").start();
    }

    private void showPasswordSignIn() {
        AtomicBoolean cancelled = new AtomicBoolean();
        LinearLayout body = new LinearLayout(activity);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setPadding(activity.dp(20), activity.dp(8), activity.dp(20), 0);
        EditText user = field(t("Nombre de cuenta de Steam", "Steam account name"), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        EditText password = field(t("Contraseña", "Password"), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        body.addView(user); body.addView(password);
        body.addView(activity.uiText(t("La contraseña va cifrada directo a Steam. OpenBonk no la guarda: solo guarda la sesión, protegida en este teléfono.",
            "Your password goes straight to Steam, encrypted. OpenBonk never stores it: it only keeps the session, protected on this phone."), 12, MUTED));
        TextView state = activity.uiText("", 12, MUTED);
        body.addView(state);
        AlertDialog dialog = new AlertDialog.Builder(activity).setTitle(t("Iniciar sesión con Steam", "Sign in with Steam"))
            .setView(scroll(body))
            .setPositiveButton(t("Iniciar sesión", "Sign in"), null)
            .setNegativeButton(t("Cancelar", "Cancel"), (d, w) -> cancelled.set(true))
            .create();
        dialog.setOnDismissListener(d -> cancelled.set(true));
        activity.showDialog(dialog);
        Button go = dialog.getButton(AlertDialog.BUTTON_POSITIVE);
        go.setOnClickListener(v -> {
            String name = user.getText().toString().trim(), secret = password.getText().toString();
            if (name.isEmpty() || secret.isEmpty()) { state.setText(t("Escribí la cuenta y la contraseña.", "Enter the account name and password.")); return; }
            go.setEnabled(false); user.setEnabled(false); password.setEnabled(false);
            state.setText(t("Conectando con Steam…", "Connecting to Steam…"));
            new Thread(() -> {
                try {
                    LauncherSteamAuth.Result result = LauncherSteamAuth.signInWithPassword(activity, name, secret, codeListener(), cancelled);
                    activity.runOnUiThread(() -> { dialog.dismiss(); signedIn(result); });
                } catch (CancellationException e) {
                    // Closed by the player.
                } catch (IOException | RuntimeException e) {
                    android.util.Log.w("OpenBonk", "Steam sign-in failed", e);
                    if (!cancelled.get()) activity.runOnUiThread(() -> {
                        state.setText(t("No se pudo iniciar sesión: ", "Could not sign in: ") + reason(e));
                        go.setEnabled(true); user.setEnabled(true); password.setEnabled(true);
                    });
                }
            }, "openbonk-steam-password").start();
        });
    }

    private LauncherSteamAuth.Listener codeListener() {
        return new LauncherSteamAuth.Listener() {
            @Override public void showQr(String url) { }
            @Override public CompletableFuture<String> askCode(String emailHint, boolean canApprove, boolean previousWrong) {
                CompletableFuture<String> answer = new CompletableFuture<>();
                activity.runOnUiThread(() -> {
                    String text = emailHint != null
                        ? t("Escribí el código que Steam mandó a tu correo", "Enter the code Steam sent to your e-mail") + (emailHint.isEmpty() ? "." : " (" + emailHint + ").")
                        : t("Escribí el código de Steam Guard de la app de Steam.", "Enter the Steam Guard code from the Steam app.");
                    if (canApprove) text += t("\nTambién podés aprobar el inicio de sesión en la app de Steam.", "\nYou can also approve the sign-in in the Steam app.");
                    if (previousWrong) text = t("El código no era correcto. ", "That code was not right. ") + text;
                    EditText code = field(t("Código", "Code"), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
                    LinearLayout box = new LinearLayout(activity);
                    box.setPadding(activity.dp(20), 0, activity.dp(20), 0);
                    box.addView(code, new LinearLayout.LayoutParams(-1, -2));
                    AlertDialog dialog = new AlertDialog.Builder(activity).setTitle("Steam Guard").setMessage(text).setView(box)
                        .setPositiveButton(t("Enviar", "Send"), (d, w) -> answer.complete(code.getText().toString()))
                        .setNegativeButton(t("Cancelar", "Cancel"), (d, w) -> answer.cancel(true))
                        .create();
                    dialog.setOnCancelListener(d -> answer.cancel(true));
                    codeDialog = dialog;
                    activity.showDialog(dialog);
                });
                return answer;
            }
            @Override public void codeNotNeeded() {
                activity.runOnUiThread(() -> { if (codeDialog != null && codeDialog.isShowing()) codeDialog.dismiss(); codeDialog = null; });
            }
        };
    }

    private void signedIn(LauncherSteamAuth.Result result) {
        refresh();
        activity.useSteamName(result.personaName, true);
        String shown = result.personaName != null ? result.personaName : result.account.accountName;
        if (!result.ownsGame) {
            message(t("Iniciaste sesión como ", "Signed in as ") + shown
                + t(", pero esta cuenta no tiene Megabonk en Steam. Podés seguir usando el ZIP de archivos del juego.",
                    ", but this account does not own Megabonk on Steam. You can keep using the game files ZIP."));
            return;
        }
        if (dataReady) {
            message(t("Listo. Antes de cada partida, OpenBonk sincroniza tu progreso con Steam Cloud, y lo sube cuando cerrás el juego. Podés desactivarlo en esta sección.",
                "Done. Before each run OpenBonk syncs your progress with Steam Cloud, and uploads it after you close the game. You can turn this off in this section."));
            return;
        }
        activity.showDialog(new AlertDialog.Builder(activity).setTitle("Steam")
            .setMessage(t("Listo. ¿Descargar ahora los archivos de Megabonk desde Steam? Son unos 200 MB; conviene usar Wi-Fi.",
                "Done. Download the Megabonk files from Steam now? It is about 200 MB; Wi-Fi is best."))
            .setPositiveButton(t("Descargar", "Download"), (d, w) -> activity.startSteamDownload())
            .setNegativeButton(t("Más tarde", "Later"), null)
            .create());
    }

    private void confirmSignOut() {
        activity.showDialog(new AlertDialog.Builder(activity).setTitle(t("Cerrar sesión de Steam", "Sign out of Steam"))
            .setMessage(t("OpenBonk va a olvidar la sesión de Steam de este teléfono. Tus partidas y los archivos del juego quedan como están.",
                "OpenBonk will forget this phone's Steam session. Your saves and game files stay as they are."))
            .setPositiveButton(t("Cerrar sesión", "Sign out"), (d, w) -> {
                LauncherSteamSyncJob.cancel(activity);
                LauncherSteamAccount.clear(activity);
                refresh();
            })
            .setNegativeButton(t("Cancelar", "Cancel"), null)
            .create());
    }

    // ---- Steam Cloud before a run ----

    /** Syncs with Steam Cloud, asking on a conflict, then runs proceed on the UI thread. */
    void syncBeforePlay(Runnable proceed) {
        AlertDialog progress = new AlertDialog.Builder(activity).setTitle("Steam Cloud")
            .setMessage(t("Sincronizando tu progreso…", "Syncing your progress…")).setCancelable(false).create();
        activity.showDialog(progress);
        new Thread(() -> {
            String failure = null; boolean refused = false, stop = false, paused = false;
            try {
                if (!LauncherSteamCloud.LOCK.tryLock(90, TimeUnit.SECONDS)) throw new IOException(t("otra sincronización sigue en curso", "another sync is still running"));
                try {
                    LauncherSteamAccount account = LauncherSteamAccount.load(activity);
                    if (account != null) try (LauncherSteamClient steam = LauncherSteamClient.open(activity, account)) {
                        LauncherSteamSync.Plan plan = LauncherSteamSync.plan(activity, steam, account);
                        LauncherSteamCloudPlan.Action action = plan.action;
                        if (action == LauncherSteamCloudPlan.Action.CONFLICT) {
                            activity.runOnUiThread(progress::hide);
                            action = askConflict(plan);
                            activity.runOnUiThread(progress::show);
                            if (action == null) stop = true;
                            else if (action == LauncherSteamCloudPlan.Action.UPLOAD) LauncherSteamCloud.backupRemote(activity, steam, plan.remote);
                        } else if (action == LauncherSteamCloudPlan.Action.UPLOAD && plan.uploadPaused()) {
                            action = LauncherSteamCloudPlan.Action.NONE;
                            paused = true;
                        } else if (action == LauncherSteamCloudPlan.Action.UPLOAD && plan.modded) {
                            activity.runOnUiThread(progress::hide);
                            if (!askModdedUpload()) action = LauncherSteamCloudPlan.Action.NONE;
                            activity.runOnUiThread(progress::show);
                        }
                        if (!stop && action != null && action != LauncherSteamCloudPlan.Action.NONE) LauncherSteamSync.apply(activity, steam, account, plan, action);
                    }
                } finally {
                    LauncherSteamCloud.LOCK.unlock();
                }
            } catch (LauncherSteamClient.SessionRefusedException e) {
                refused = true;
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                failure = reason(e);
            } catch (IOException | RuntimeException e) {
                android.util.Log.w("OpenBonk", "Steam Cloud sync before the game failed", e);
                failure = reason(e);
            }
            String error = failure; boolean expired = refused, cancelled = stop, waiting = paused;
            activity.runOnUiThread(() -> {
                progress.dismiss();
                refresh();
                if (cancelled) return;
                if (error == null && !expired) {
                    if (waiting) android.widget.Toast.makeText(activity, t("Steam Cloud: tu progreso no se sube mientras uses mods que lo cambian.",
                        "Steam Cloud: your progress is not uploaded while mods that change it are on."), android.widget.Toast.LENGTH_LONG).show();
                    proceed.run();
                    return;
                }
                String text = expired
                    ? t("Steam cerró la sesión de este teléfono. Volvé a iniciar sesión para sincronizar.", "Steam ended this phone's session. Sign in again to sync.")
                    : t("No se pudo sincronizar con Steam Cloud: ", "Could not sync with Steam Cloud: ") + error;
                activity.showDialog(new AlertDialog.Builder(activity).setTitle("Steam Cloud")
                    .setMessage(text + t("\n\n¿Jugar igual? Tu progreso se sube después, cuando haya conexión.", "\n\nPlay anyway? Your progress is uploaded later, when there is a connection."))
                    .setPositiveButton(t("Jugar igual", "Play anyway"), (d, w) -> proceed.run())
                    .setNegativeButton(t("Cancelar", "Cancel"), null)
                    .create());
            });
        }, "openbonk-steam-sync").start();
    }

    /**
     * Asks which copy to keep. Returns UPLOAD (this phone), DOWNLOAD (Steam
     * Cloud), NONE (play without syncing, while uploads are paused) or null (cancel).
     */
    private LauncherSteamCloudPlan.Action askConflict(LauncherSteamSync.Plan plan) throws InterruptedException {
        CompletableFuture<LauncherSteamCloudPlan.Action> choice = new CompletableFuture<>();
        activity.runOnUiThread(() -> {
            DateFormat format = DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT);
            Date local = plan.localTime, remote = plan.remote.newest();
            String text = t("Tu progreso cambió en este teléfono y en Steam Cloud desde la última sincronización.",
                    "Your progress changed on this phone and in Steam Cloud since the last sync.")
                + t("\n\nEste teléfono: ", "\n\nThis phone: ") + (local == null ? "—" : format.format(local))
                + t("\nSteam Cloud: ", "\nSteam Cloud: ") + (remote == null ? "—" : format.format(remote));
            if (plan.uploadPaused()) text += t("\n\nMientras estén activados ", "\n\nWhile ") + String.join(", ", plan.progressMods)
                + t(", el progreso de este teléfono no se sube. Podés traer el de Steam Cloud (el de este teléfono queda como copia de seguridad) o jugar sin sincronizar.",
                    " are on, this phone's progress is not uploaded. You can bring in Steam Cloud's (this phone's stays as a backup) or play without syncing.");
            else {
                if (plan.modded) text += t("\n\nEl progreso de este teléfono incluye partidas con mods que cambian el progreso.",
                    "\n\nThis phone's progress includes runs with mods that change progress.");
                text += t("\n\nElegí cuál conservar. La otra queda como copia de seguridad en este teléfono.",
                    "\n\nChoose which one to keep. The other one stays as a backup on this phone.");
            }
            AlertDialog.Builder builder = new AlertDialog.Builder(activity).setTitle(t("Partida en dos lugares", "Progress in two places"))
                .setMessage(text)
                .setPositiveButton(t("Usar la de Steam Cloud", "Use Steam Cloud's"), (d, w) -> choice.complete(LauncherSteamCloudPlan.Action.DOWNLOAD))
                .setNegativeButton(t("Cancelar", "Cancel"), (d, w) -> choice.complete(null));
            if (plan.uploadPaused()) builder.setNeutralButton(t("Jugar sin sincronizar", "Play without syncing"), (d, w) -> choice.complete(LauncherSteamCloudPlan.Action.NONE));
            else builder.setNeutralButton(t("Usar la de este teléfono", "Use this phone's"), (d, w) -> choice.complete(LauncherSteamCloudPlan.Action.UPLOAD));
            AlertDialog dialog = builder.create();
            dialog.setOnCancelListener(d -> choice.complete(null));
            activity.showDialog(dialog);
        });
        try { return choice.get(); }
        catch (java.util.concurrent.ExecutionException e) { return null; }
    }

    /** Asks before uploading progress made with progress-changing mods. */
    private boolean askModdedUpload() throws InterruptedException {
        CompletableFuture<Boolean> choice = new CompletableFuture<>();
        activity.runOnUiThread(() -> {
            AlertDialog dialog = new AlertDialog.Builder(activity).setTitle("Steam Cloud")
                .setMessage(t("Desde la última sincronización jugaste con mods que cambian el progreso, como Unlock Everything o Item Lab. ¿Subir este progreso a Steam Cloud? Tu PC lo va a recibir y las misiones completadas pueden desbloquear logros de Steam.",
                    "Since the last sync you played with mods that change progress, such as Unlock Everything or Item Lab. Upload this progress to Steam Cloud? Your PC will receive it, and completed quests can unlock Steam achievements."))
                .setPositiveButton(t("Subir", "Upload"), (d, w) -> choice.complete(true))
                .setNegativeButton(t("No subir", "Don't upload"), (d, w) -> choice.complete(false))
                .create();
            dialog.setOnCancelListener(d -> choice.complete(false));
            activity.showDialog(dialog);
        });
        try { return choice.get(); }
        catch (java.util.concurrent.ExecutionException e) { return false; }
    }

    // ---- Helpers ----

    private void message(String text) {
        activity.showDialog(new AlertDialog.Builder(activity).setTitle("Steam").setMessage(text).setPositiveButton("OK", null).create());
    }

    private android.widget.ScrollView scroll(View content) {
        android.widget.ScrollView scroll = new android.widget.ScrollView(activity);
        scroll.addView(content);
        return scroll;
    }

    private EditText field(String hint, int type) {
        EditText field = new EditText(activity);
        field.setHint(hint); field.setInputType(type); field.setSingleLine(true);
        field.setTextColor(INK); field.setHintTextColor(MUTED);
        return field;
    }

    String reason(Throwable e) {
        if (e instanceof LauncherSteamDepot.NotOwnedException) return t("esta cuenta no tiene Megabonk", "this account does not own Megabonk");
        if (e instanceof LauncherSaveCheck.ModDataException)
            return t("tu partida todavía mezcla progreso de mods; abrí el juego una vez para que lo separe y después se sincroniza",
                "your save still mixes in mod progress; open the game once so it separates it, then it syncs");
        if (e instanceof LauncherSteamDepot.VersionMismatchException)
            return t("Steam tiene una versión de Megabonk que esta versión de OpenBonk todavía no soporta", "Steam has a Megabonk version this OpenBonk version does not support yet");
        Throwable cause = e;
        while (cause.getCause() != null && cause.getMessage() == null) cause = cause.getCause();
        String text = cause.getMessage();
        return text == null || text.isEmpty() ? cause.getClass().getSimpleName() : text;
    }

    private static Bitmap qrBitmap(String text, int size) {
        try {
            Map<EncodeHintType, Object> hints = new HashMap<>();
            hints.put(EncodeHintType.MARGIN, 2);
            BitMatrix matrix = new QRCodeWriter().encode(text, BarcodeFormat.QR_CODE, size, size, hints);
            int[] pixels = new int[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) pixels[y * size + x] = matrix.get(x, y) ? Color.BLACK : Color.WHITE;
            return Bitmap.createBitmap(pixels, size, size, Bitmap.Config.ARGB_8888);
        } catch (WriterException | IllegalArgumentException e) {
            android.util.Log.w("OpenBonk", "Could not draw the Steam QR code", e);
            return null;
        }
    }
}
