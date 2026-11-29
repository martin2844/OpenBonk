#   if defined(__ANDROID__) && !defined(STACK_GROWS_UP)
      /* OpenBonk: report a replaced stack range now that threads run. */
      if (GC_ob_log_pending) {
        GC_ob_log_pending = FALSE;
        __android_log_print(ANDROID_LOG_WARN, "OpenBonk",
                            "GC: thread stack range %p-%p was not a stack;"
                            " scanned %lu bytes of its mappings instead",
                            (void *)GC_ob_log_lo, (void *)GC_ob_log_hi,
                            (unsigned long)GC_ob_log_scanned);
      }
#   endif
