package com.megabonk.launcher;

import android.content.Context;
import android.os.Build;
import java.io.IOException;
import java.util.List;
import java.util.concurrent.CancellationException;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.atomic.AtomicBoolean;
import in.dragonbra.javasteam.enums.EResult;
import in.dragonbra.javasteam.protobufs.steamclient.SteammessagesAuthSteamclient.CAuthentication_AllowedConfirmation;
import in.dragonbra.javasteam.protobufs.steamclient.SteammessagesAuthSteamclient.EAuthSessionGuardType;
import in.dragonbra.javasteam.steam.authentication.AuthPollResult;
import in.dragonbra.javasteam.steam.authentication.AuthSession;
import in.dragonbra.javasteam.steam.authentication.AuthSessionDetails;
import in.dragonbra.javasteam.steam.authentication.AuthenticationException;
import in.dragonbra.javasteam.steam.authentication.CredentialsAuthSession;
import in.dragonbra.javasteam.steam.authentication.QrAuthSession;
import in.dragonbra.javasteam.steam.handlers.steamapps.SteamApps;
import in.dragonbra.javasteam.steam.handlers.steamapps.callback.DepotKeyCallback;
import in.dragonbra.javasteam.steam.handlers.steamuser.callback.LoggedOnCallback;

/**
 * Steam sign-in: a QR code approved in the Steam mobile app, or an account
 * name and password with Steam Guard. Runs on a background thread. The
 * password is sent to Steam (encrypted with Steam's key) and never stored.
 */
final class LauncherSteamAuth {
    /** Called from the sign-in thread; implementations post to the UI thread. */
    interface Listener {
        void showQr(String challengeUrl);
        /**
         * Asks for a Steam Guard code. emailHint is the e-mail domain for an
         * e-mail code, or null for the mobile authenticator. canApprove means
         * the player can also approve the sign-in in the Steam app instead.
         */
        CompletableFuture<String> askCode(String emailHint, boolean canApprove, boolean previousWrong);
        /** The sign-in no longer needs the code that was asked for. */
        void codeNotNeeded();
    }

    static final class Result {
        final LauncherSteamAccount account;
        final boolean ownsGame;
        /** The Steam profile name, or null if Steam did not send it in time. */
        final String personaName;
        Result(LauncherSteamAccount account, boolean ownsGame, String personaName) {
            this.account = account; this.ownsGame = ownsGame; this.personaName = personaName;
        }
    }

    private static AuthSessionDetails details() {
        AuthSessionDetails details = new AuthSessionDetails();
        details.deviceFriendlyName = "OpenBonk (" + Build.MODEL + ")";
        details.persistentSession = true;
        return details;
    }

    static Result signInWithQr(Context context, Listener listener, AtomicBoolean cancelled) throws IOException {
        try (LauncherSteamClient steam = new LauncherSteamClient(context)) {
            steam.connect();
            QrAuthSession session = call(() -> steam.client.getAuthentication().beginAuthSessionViaQR(details(), steam.scope),
                "start the QR sign-in");
            session.setChallengeUrlChanged(changed -> { if (changed != null) listener.showQr(changed.getChallengeUrl()); });
            listener.showQr(session.getChallengeUrl());
            AuthPollResult result = null;
            while (result == null) result = poll(steam, session, cancelled);
            return finish(context, steam, result, session.getClientID());
        }
    }

    static Result signInWithPassword(Context context, String username, String password, Listener listener,
                                     AtomicBoolean cancelled) throws IOException {
        try (LauncherSteamClient steam = new LauncherSteamClient(context)) {
            steam.connect();
            AuthSessionDetails details = details();
            details.username = username;
            details.password = password;
            CredentialsAuthSession session = call(() -> steam.client.getAuthentication().beginAuthSessionViaCredentials(details, steam.scope),
                "start the sign-in");
            List<CAuthentication_AllowedConfirmation> allowed = session.getAllowedConfirmations();
            boolean approve = false, none = false; EAuthSessionGuardType codeType = null; String emailHint = null;
            for (CAuthentication_AllowedConfirmation confirmation : allowed) {
                EAuthSessionGuardType type = confirmation.getConfirmationType();
                if (type == EAuthSessionGuardType.k_EAuthSessionGuardType_None) none = true;
                else if (type == EAuthSessionGuardType.k_EAuthSessionGuardType_DeviceConfirmation) approve = true;
                else if (type == EAuthSessionGuardType.k_EAuthSessionGuardType_DeviceCode && codeType == null) codeType = type;
                else if (type == EAuthSessionGuardType.k_EAuthSessionGuardType_EmailCode && codeType == null) {
                    codeType = type; emailHint = confirmation.getAssociatedMessage();
                }
            }
            CompletableFuture<String> code = !none && codeType != null
                ? listener.askCode(codeType == EAuthSessionGuardType.k_EAuthSessionGuardType_EmailCode
                    ? (emailHint == null ? "" : emailHint) : null, approve, false)
                : null;
            AuthPollResult result = null;
            try {
                while (result == null) {
                    if (code != null && code.isDone()) {
                        String value;
                        try { value = code.get(); }
                        catch (ExecutionException | InterruptedException | CancellationException e) { throw new CancellationException("sign-in cancelled"); }
                        try {
                            String typed = value.trim(); EAuthSessionGuardType type = codeType;
                            call(() -> session.sendSteamGuardCode(typed, type, steam.scope), "check the Steam Guard code");
                            code = null;
                        } catch (IOException e) {
                            if (!wrongCode(e)) throw e;
                            code = listener.askCode(codeType == EAuthSessionGuardType.k_EAuthSessionGuardType_EmailCode
                                ? (emailHint == null ? "" : emailHint) : null, approve, true);
                            continue;
                        }
                    }
                    result = poll(steam, session, cancelled);
                }
            } finally {
                if (code != null) { code.cancel(true); listener.codeNotNeeded(); }
            }
            return finish(context, steam, result, session.getClientID());
        }
    }

    private static boolean wrongCode(IOException e) {
        Throwable cause = e;
        while (cause != null && !(cause instanceof AuthenticationException)) cause = cause.getCause();
        if (!(cause instanceof AuthenticationException)) return false;
        EResult result = ((AuthenticationException) cause).getResult();
        return result == EResult.InvalidLoginAuthCode || result == EResult.TwoFactorCodeMismatch;
    }

    /** Waits one polling interval and asks Steam whether the sign-in was approved. */
    private static AuthPollResult poll(LauncherSteamClient steam, AuthSession session, AtomicBoolean cancelled) throws IOException {
        long interval = Math.max(1000L, (long) (session.getPollingInterval() * 1000f));
        for (long waited = 0; waited < interval; waited += 250) {
            if (cancelled.get()) throw new CancellationException("sign-in cancelled");
            try { Thread.sleep(250); }
            catch (InterruptedException e) { Thread.currentThread().interrupt(); throw new CancellationException("sign-in cancelled"); }
        }
        return call(() -> session.pollAuthSessionStatus(steam.scope), "check the sign-in");
    }

    private interface SteamCall<T> { CompletableFuture<T> start() throws Exception; }

    /** JavaSteam declares AuthenticationException as checked; report it as an IOException with the cause kept. */
    private static <T> T call(SteamCall<T> call, String action) throws IOException {
        CompletableFuture<T> future;
        try { future = call.start(); }
        catch (IOException | RuntimeException e) { throw e instanceof IOException ? (IOException) e : new IOException("Could not " + action, e); }
        catch (Exception e) { throw new IOException("Could not " + action + ": " + e.getMessage(), e); }
        return LauncherSteamClient.await(future, action);
    }

    /** Logs on with the new session, saves it and checks that the account owns Megabonk. */
    private static Result finish(Context context, LauncherSteamClient steam, AuthPollResult result, long clientId) throws IOException {
        LoggedOnCallback logon = steam.logOn(result.getAccountName(), result.getRefreshToken());
        long steamId = logon.getClientSteamID() == null ? 0L : logon.getClientSteamID().convertToUInt64();
        if (steamId == 0L) throw new IOException("Steam did not return the account ID");
        try {
            LauncherSteamAccount.save(context, result.getAccountName(), steamId, result.getRefreshToken(), result.getNewGuardData(), clientId);
        } catch (Exception e) {
            throw new IOException("Could not save the Steam session: " + e.getMessage(), e);
        }
        LauncherSteamAccount account = LauncherSteamAccount.load(context);
        if (account == null) throw new IOException("Could not read the saved Steam session");
        boolean owns = ownsGame(steam);
        String persona = steam.personaName(5000);
        LauncherSteamAccount.setPersonaName(context, persona);
        return new Result(account, owns, persona);
    }

    /** Steam only hands out a depot key to accounts that own the game. */
    static boolean ownsGame(LauncherSteamClient steam) throws IOException {
        DepotKeyCallback key = LauncherSteamClient.await(steam.handler(SteamApps.class)
            .getDepotDecryptionKey(LauncherSteamInventory.DEPOT_ID, LauncherSteamInventory.APP_ID).toFuture(), "check game ownership");
        return key.getResult() == EResult.OK;
    }

    private LauncherSteamAuth() {}
}
