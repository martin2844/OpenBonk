package com.megabonk.launcher;

import java.io.*;
import java.nio.file.Files;
import java.nio.file.LinkOption;

/** Stages a Steam ZIP and a locally generated OBB before publishing them as a pair. */
final class LauncherPreparedSteamImport {
    interface Generator { void prepare(File steamZip, File newObb) throws IOException; }
    interface RejectionReason { String explain(File steamZip); }

    static void install(InputStream selected, File work, File obb, File steam,
                        SplitFileRecovery.Validator steamValidator,
                        SplitFileRecovery.Validator obbValidator,
                        long zipLimit, Generator generator) throws IOException {
        install(selected, work, obb, steam, steamValidator, obbValidator, zipLimit, generator, null);
    }

    static void install(InputStream selected, File work, File obb, File steam,
                        SplitFileRecovery.Validator steamValidator,
                        SplitFileRecovery.Validator obbValidator,
                        long zipLimit, Generator generator, RejectionReason rejectionReason) throws IOException {
        if (selected == null || generator == null || zipLimit <= 0 ||
            Files.isSymbolicLink(work.toPath()) || !Files.isDirectory(work.toPath(), LinkOption.NOFOLLOW_LINKS))
            throw new IOException("invalid preparation input");
        File stagedZip = File.createTempFile("openbonk-steam-import-", ".zip", work);
        try {
            try (FileOutputStream out = new FileOutputStream(stagedZip)) {
                byte[] buffer = new byte[65536]; long total = 0; int n;
                while ((n = selected.read(buffer)) != -1) {
                    if (n > zipLimit - total) throw new IOException("ZIP too large");
                    out.write(buffer, 0, n); total += n;
                }
                if (total == 0) throw new IOException("empty ZIP");
                out.getFD().sync();
            }
            installStaged(stagedZip, work, obb, steam, steamValidator, obbValidator, zipLimit, generator, rejectionReason);
        } finally {
            stagedZip.delete();
        }
    }

    /**
     * Like install, for a ZIP already written inside work (the Steam download).
     * Afterwards the ZIP has either been published as the pending Steam ZIP or
     * deleted.
     */
    static void installStaged(File stagedZip, File work, File obb, File steam,
                              SplitFileRecovery.Validator steamValidator,
                              SplitFileRecovery.Validator obbValidator,
                              long zipLimit, Generator generator, RejectionReason rejectionReason) throws IOException {
        if (generator == null || zipLimit <= 0 || Files.isSymbolicLink(stagedZip.toPath())
            || !Files.isRegularFile(stagedZip.toPath(), LinkOption.NOFOLLOW_LINKS)
            || !work.getCanonicalFile().equals(stagedZip.getCanonicalFile().getParentFile()))
            throw new IOException("invalid preparation input");
        if (stagedZip.length() == 0) throw new IOException("empty ZIP");
        if (stagedZip.length() > zipLimit) throw new IOException("ZIP too large");
        File generated = null;
        try {
            if (!steamValidator.valid(stagedZip)) {
                String reason = rejectionReason == null ? null : rejectionReason.explain(stagedZip);
                throw new IOException(reason == null ? "incompatible ZIP" : reason);
            }
            generated = File.createTempFile("openbonk-generated-obb-", ".tmp", work);
            if (!generated.delete()) throw new IOException("cannot reserve output");
            try { generator.prepare(stagedZip, generated); }
            catch (LinkageError e) { throw new IOException("native converter unavailable", e); }
            if (!obbValidator.valid(generated)) throw new IOException("generated OBB differs");
            LauncherDataBundle.installPrepared(generated, stagedZip, obb, steam, obbValidator, steamValidator);
        } finally {
            if (generated != null) generated.delete();
            stagedZip.delete();
        }
    }
    private LauncherPreparedSteamImport() {}
}
