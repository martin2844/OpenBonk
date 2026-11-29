#       if defined(__ANDROID__) && !defined(STACK_GROWS_UP)
          /* OpenBonk: see GC_ob_push_unexpected_stack. */
          if (GC_ob_unexpected_stack_range(lo, hi)) {
            total_size += GC_ob_push_unexpected_stack(lo, hi);
            continue;
          }
#       endif
