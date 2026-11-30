package com.megabonk.launcher;

import android.content.Context;
import java.io.File;
import java.io.IOException;
import java.util.concurrent.CancellationException;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import in.dragonbra.javasteam.enums.EResult;
import in.dragonbra.javasteam.networking.steam3.ProtocolTypes;
import in.dragonbra.javasteam.steam.discovery.FileServerListProvider;
import in.dragonbra.javasteam.steam.handlers.ClientMsgHandler;
import in.dragonbra.javasteam.steam.handlers.steamuser.LogOnDetails;
import in.dragonbra.javasteam.steam.handlers.steamfriends.SteamFriends;
import in.dragonbra.javasteam.steam.handlers.steamuser.SteamUser;
import in.dragonbra.javasteam.steam.handlers.steamuser.callback.AccountInfoCallback;
import in.dragonbra.javasteam.steam.handlers.steamuser.callback.LoggedOnCallback;
import in.dragonbra.javasteam.steam.steamclient.SteamClient;
import in.dragonbra.javasteam.steam.steamclient.callbackmgr.CallbackManager;
import in.dragonbra.javasteam.steam.steamclient.callbacks.ConnectedCallback;
import in.dragonbra.javasteam.steam.steamclient.callbacks.DisconnectedCallback;
import in.dragonbra.javasteam.steam.steamclient.configuration.SteamConfiguration;
import kotlin.coroutines.AbstractCoroutineContextElement;
import kotlin.coroutines.CoroutineContext;
import kotlinx.coroutines.CoroutineExceptionHandler;
import kotlinx.coroutines.CoroutineScope;
import kotlinx.coroutines.CoroutineScopeKt;
import kotlinx.coroutines.Deferred;
import kotlinx.coroutines.Dispatchers;
import kotlinx.coroutines.SupervisorKt;
import kotlinx.coroutines.future.FutureKt;

/**
 * One connection to Steam through JavaSteam. Create it on a background thread,
 * use it for one task (sign in, download, cloud sync) and close it.
 */
final class LauncherSteamClient implements AutoCloseable {
    static final long TIMEOUT_SECONDS = 30;

    /** Thrown when Steam refuses a saved session, so the player has to sign in again. */
    static final class SessionRefusedException extends IOException {
        final EResult result;
        SessionRefusedException(EResult result) { super("Steam refused the saved session: " + result); this.result = result; }
    }

    final Context context;
    final CoroutineScope scope;
    final SteamClient client;
    private final CallbackManager callbacks;
    private final Thread loop;
    private volatile boolean running = true;
    private final CompletableFuture<Void> connected = new CompletableFuture<>();
    private final CompletableFuture<LoggedOnCallback> loggedOn = new CompletableFuture<>();
    private final CompletableFuture<String> persona = new CompletableFuture<>();

    LauncherSteamClient(Context context) {
        this.context = context.getApplicationContext();
        avoidHardwareProbe();
        scope = CoroutineScopeKt.CoroutineScope(Dispatchers.getIO().plus(SupervisorKt.SupervisorJob(null)).plus(new LogFailures()));
        File servers = new File(this.context.getFilesDir(), "steam-cm-servers.bin");
        int cell = LauncherSteamAccount.cellId(this.context);
        SteamConfiguration configuration = SteamConfiguration.create(builder -> {
            builder.withProtocolTypes(ProtocolTypes.WEB_SOCKET);
            builder.withServerListProvider(new FileServerListProvider(servers));
            if (cell > 0) builder.withCellID(cell);
        });
        client = new SteamClient(configuration, scope);
        callbacks = new CallbackManager(client);
        callbacks.subscribe(ConnectedCallback.class, callback -> connected.complete(null));
        callbacks.subscribe(DisconnectedCallback.class, callback -> {
            IOException lost = new IOException("Disconnected from Steam");
            connected.completeExceptionally(lost);
            loggedOn.completeExceptionally(lost);
        });
        callbacks.subscribe(LoggedOnCallback.class, loggedOn::complete);
        // Steam sends the profile name right after the logon; keep it current for the launcher.
        callbacks.subscribe(AccountInfoCallback.class, info -> {
            LauncherSteamAccount.setPersonaName(this.context, info.getPersonaName());
            persona.complete(info.getPersonaName());
        });
        loop = new Thread(() -> {
            while (running) {
                // JavaSteam waits with runBlocking, which can throw InterruptedException undeclared.
                try { callbacks.runWaitCallbacks(500L); }
                catch (Exception e) { if (running) android.util.Log.w("OpenBonk", "Steam callback failed", e); }
            }
        }, "openbonk-steam-callbacks");
        loop.setDaemon(true);
        loop.start();
    }

    void connect() throws IOException {
        client.connect();
        await(connected, "connect to Steam");
    }

    /** Logs on with a saved session token and remembers the Steam cell for faster servers next time. */
    LoggedOnCallback logOn(String accountName, String refreshToken) throws IOException {
        LogOnDetails details = new LogOnDetails();
        details.setUsername(accountName);
        details.setAccessToken(refreshToken); // JavaSteam's name; it takes the refresh token.
        details.setShouldRememberPassword(true);
        details.setLoginID(LauncherSteamAccount.loginId(context));
        handler(SteamUser.class).logOn(details);
        LoggedOnCallback result = await(loggedOn, "sign in to Steam");
        EResult code = result.getResult();
        if (code == EResult.AccessDenied || code == EResult.Expired || code == EResult.Revoked
            || code == EResult.InvalidPassword || code == EResult.InvalidSignature) throw new SessionRefusedException(code);
        if (code != EResult.OK) throw new IOException("Steam sign-in failed: " + code);
        LauncherSteamAccount.setCellId(context, result.getCellID());
        return result;
    }

    /** Connects and logs on with the saved account. Signs out locally if Steam refuses the session. */
    static LauncherSteamClient open(Context context, LauncherSteamAccount account) throws IOException {
        LauncherSteamClient steam = new LauncherSteamClient(context);
        try {
            steam.connect();
            steam.logOn(account.accountName, account.refreshToken);
            return steam;
        } catch (SessionRefusedException e) {
            steam.close();
            LauncherSteamAccount.clear(context);
            throw e;
        } catch (IOException | RuntimeException e) {
            steam.close();
            throw e;
        }
    }

    /** The Steam profile name, waiting up to waitMs for Steam to send it after the logon. */
    String personaName(long waitMs) {
        try { return persona.get(waitMs, TimeUnit.MILLISECONDS); }
        catch (InterruptedException e) { Thread.currentThread().interrupt(); }
        catch (ExecutionException | TimeoutException | CancellationException e) { /* fall back below */ }
        SteamFriends friends = client.getHandler(SteamFriends.class);
        return friends == null ? null : friends.getPersonaName();
    }

    <T extends ClientMsgHandler> T handler(Class<T> type) {
        T handler = client.getHandler(type);
        if (handler == null) throw new IllegalStateException("missing Steam handler " + type.getSimpleName());
        return handler;
    }

    static <T> T await(CompletableFuture<T> future, String action) throws IOException {
        return await(future, action, TIMEOUT_SECONDS);
    }

    static <T> T await(CompletableFuture<T> future, String action, long seconds) throws IOException {
        try {
            return future.get(seconds, TimeUnit.SECONDS);
        } catch (InterruptedException e) {
            future.cancel(true);
            Thread.currentThread().interrupt();
            throw new IOException("Interrupted while trying to " + action, e);
        } catch (TimeoutException e) {
            future.cancel(true);
            throw new IOException("Steam did not answer in time while trying to " + action, e);
        } catch (CancellationException e) {
            throw new IOException("Cancelled while trying to " + action, e);
        } catch (ExecutionException e) {
            Throwable cause = e.getCause() == null ? e : e.getCause();
            if (cause instanceof IOException) throw (IOException) cause;
            throw new IOException("Could not " + action + ": " + cause, cause);
        }
    }

    <T> T await(Deferred<T> deferred, String action) throws IOException {
        return await(FutureKt.asCompletableFuture(deferred), action);
    }

    @Override public void close() {
        running = false;
        try {
            if (client.isConnected()) {
                if (loggedOn.isDone() && !loggedOn.isCompletedExceptionally()) client.getHandler(SteamUser.class).logOff();
                client.disconnect();
            }
        } catch (RuntimeException e) {
            android.util.Log.w("OpenBonk", "Could not close the Steam connection cleanly", e);
        }
        CoroutineScopeKt.cancel(scope, null);
        // The callback thread notices running == false within its 500 ms wait.
    }

    /** A JavaSteam background task that fails must not take the whole launcher down. */
    private static final class LogFailures extends AbstractCoroutineContextElement implements CoroutineExceptionHandler {
        LogFailures() { super(CoroutineExceptionHandler.Key); }
        @Override public void handleException(CoroutineContext context, Throwable exception) {
            android.util.Log.w("OpenBonk", "Steam background task failed", exception);
        }
    }

    /**
     * On Linux, and so on Android, JavaSteam builds its machine ID by running
     * dmidecode and lshal (lshal crashes on some phones). Set the value it falls
     * back to when both fail, before its first logon, so it runs neither.
     */
    private static void avoidHardwareProbe() {
        try {
            java.lang.reflect.Field serial = in.dragonbra.javasteam.util.HardwareUtils.class.getDeclaredField("SERIAL_NUMBER");
            serial.setAccessible(true);
            synchronized (LauncherSteamClient.class) { if (serial.get(null) == null) serial.set(null, "JavaSteam-SerialNumber"); }
        } catch (ReflectiveOperationException | RuntimeException e) {
            android.util.Log.w("OpenBonk", "Could not preset the Steam machine ID", e);
        }
    }
}
