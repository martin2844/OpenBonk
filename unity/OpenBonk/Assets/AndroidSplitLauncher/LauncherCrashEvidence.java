package com.megabonk.launcher;

import java.time.OffsetDateTime;
import java.time.format.DateTimeFormatter;
import java.time.format.DateTimeFormatterBuilder;
import java.time.format.DateTimeParseException;
import java.time.temporal.ChronoField;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

final class LauncherCrashEvidence {
    private static final Pattern PID = Pattern.compile("(?m)^pid: (\\d+), tid:");
    private static final Pattern SIGNAL = Pattern.compile("(?m)^signal (\\d+) ");
    private static final Pattern TIMESTAMP = Pattern.compile("(?m)^Timestamp: (.+)$");
    private static final DateTimeFormatter TOMBSTONE_TIME = new DateTimeFormatterBuilder()
        .appendPattern("uuuu-MM-dd HH:mm:ss")
        .appendFraction(ChronoField.NANO_OF_SECOND, 0, 9, true)
        .appendOffset("+HHMM", "Z")
        .toFormatter();
    private static final Pattern LOGCAT = Pattern.compile("^\\s*(\\d{10})\\.(\\d{3})\\s+(\\d+)\\s+");

    private LauncherCrashEvidence() { }

    static boolean matchesTombstone(String text, int pid, int signal, long startedAt, long exitedAt) {
        int backtrace = text.indexOf("\nbacktrace:");
        if (backtrace < 0 || pid <= 0 || signal <= 0) return false;
        String header = text.substring(0, backtrace);
        Matcher process = PID.matcher(header);
        Matcher fault = SIGNAL.matcher(header);
        Matcher timestamp = TIMESTAMP.matcher(header);
        if (!process.find() || !process.group(1).equals(Integer.toString(pid)) ||
                !fault.find() || !fault.group(1).equals(Integer.toString(signal)) || !timestamp.find()) return false;
        try {
            long crashedAt = OffsetDateTime.parse(timestamp.group(1).trim(), TOMBSTONE_TIME).toInstant().toEpochMilli();
            return crashedAt >= startedAt && crashedAt <= exitedAt;
        } catch (DateTimeParseException e) { return false; }
    }

    static String matchingLogcat(String text, int pid, long startedAt, long exitedAt) {
        String process = Integer.toString(pid);
        StringBuilder matched = new StringBuilder();
        for (String line : text.split("\n")) {
            Matcher row = LOGCAT.matcher(line);
            if (!row.find() || !row.group(3).equals(process)) continue;
            long time = Long.parseLong(row.group(1)) * 1000 + Integer.parseInt(row.group(2));
            if (time >= startedAt && time <= exitedAt) matched.append(line).append('\n');
        }
        return matched.toString();
    }
}
