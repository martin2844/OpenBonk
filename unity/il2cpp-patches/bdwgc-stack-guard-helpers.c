/* OpenBonk (issues #35, #52): on some phones the first garbage collection  */
/* in Unity's startup crashed with SIGBUS in GC_mark_from. The tombstones   */
/* show the collector scanning a thread "stack" that started just below the */
/* kernel's [vvar] mapping and ended at the top of the main thread's stack: */
/* tens of gigabytes. It faulted on the second [vvar] page, which raises    */
/* SIGBUS when the process has no time namespace. The stack pointer saved   */
/* for that thread was not on its stack (most likely on its signal stack).  */
/* When a range is larger than any real stack, scan the memory that can     */
/* hold that thread's pointers instead: from the saved stack pointer to the */
/* end of its own mapping (the signal frames with the saved registers), and */
/* the mapping that holds the top of the stack.                             */
#if defined(__ANDROID__) && !defined(STACK_GROWS_UP)
# include <android/log.h>
# include <fcntl.h>
# include <string.h>

  /* Far larger than any stack in use, far smaller than the bad ranges.    */
# define GC_OB_MAX_STACK_SCAN ((word)64 << 20)

  /* Reported by GC_start_world, once the other threads run again.         */
  static GC_bool GC_ob_log_pending = FALSE;
  static ptr_t GC_ob_log_lo, GC_ob_log_hi;
  static word GC_ob_log_scanned;

  static GC_bool GC_ob_unexpected_stack_range(ptr_t lo, ptr_t hi)
  {
    return (word)lo > (word)hi || (word)hi - (word)lo > GC_OB_MAX_STACK_SCAN;
  }

  static word GC_ob_parse_hex(const char **p)
  {
    word value = 0;

    for (;; ++*p) {
      char c = **p;

      if (c >= '0' && c <= '9') {
        value = (value << 4) | (word)(c - '0');
      } else if (c >= 'a' && c <= 'f') {
        value = (value << 4) | (word)(c - 'a' + 10);
      } else {
        return value;
      }
    }
  }

  /* For each addrs[i], finds the readable and writable mapping without a  */
  /* backing device (stacks, signal stacks) that contains it: found[i],    */
  /* bounds[2*i] and bounds[2*i+1]. Reads /proc/self/maps with system      */
  /* calls into a stack buffer only, because the other threads are stopped */
  /* and may hold the allocator or stdio locks.                            */
  static void GC_ob_find_mappings(const ptr_t addrs[2], ptr_t bounds[4],
                                  GC_bool found[2])
  {
    char buf[2048];
    size_t len = 0;
    int fd = open("/proc/self/maps", O_RDONLY | O_CLOEXEC);

    found[0] = found[1] = FALSE;
    if (fd < 0) return;
    for (;;) {
      ssize_t n = read(fd, buf + len, sizeof(buf) - 1 - len);
      char *line, *eol;

      if (n < 0 && errno == EINTR) continue;
      if (n <= 0) break;
      len += (size_t)n;
      buf[len] = '\0';
      for (line = buf; (eol = strchr(line, '\n')) != NULL; line = eol + 1) {
        /* start-end perms offset major:minor inode [path] */
        const char *p = line;
        word start, end;
        GC_bool usable;
        int i;

        start = GC_ob_parse_hex(&p);
        if (*p++ != '-') continue;
        end = GC_ob_parse_hex(&p);
        if (*p++ != ' ' || eol - p < 6) continue;
        usable = p[0] == 'r' && p[1] == 'w';
        p += 4;
        if (*p++ != ' ') continue;
        (void)GC_ob_parse_hex(&p);
        if (*p++ != ' ') continue;
        if (!usable || GC_ob_parse_hex(&p) != 0 || *p != ':') continue;
        for (i = 0; i < 2; i++) {
          if (!found[i] && (word)addrs[i] >= start && (word)addrs[i] < end) {
            bounds[2 * i] = (ptr_t)start;
            bounds[2 * i + 1] = (ptr_t)end;
            found[i] = TRUE;
          }
        }
      }
      len = (size_t)(buf + len - line);
      memmove(buf, line, len);
      if (len == sizeof(buf) - 1) len = 0; /* skip an over-long line */
    }
    close(fd);
  }

  /* Pushes what can hold the pointers of a thread whose saved range       */
  /* [lo, hi) is not a stack. Returns the number of bytes pushed.          */
  static word GC_ob_push_unexpected_stack(ptr_t lo, ptr_t hi)
  {
    ptr_t addrs[2];
    ptr_t bounds[4];
    GC_bool found[2];
    word scanned = 0;

    addrs[0] = lo;
    addrs[1] = hi - 1;
    GC_ob_find_mappings(addrs, bounds, found);
    if (found[1] && (word)bounds[2] <= (word)lo && (word)lo < (word)hi) {
      /* lo is on the stack after all: a really deep stack. */
      GC_push_all_stack(lo, hi);
      return (word)hi - (word)lo;
    }
    if (found[0]) {
      ptr_t end = bounds[1];

      if ((word)end - (word)lo > GC_OB_MAX_STACK_SCAN)
        end = lo + GC_OB_MAX_STACK_SCAN;
      GC_push_all_stack(lo, end);
      scanned += (word)end - (word)lo;
    }
    if (found[1]) {
      ptr_t start = bounds[2];

      if ((word)hi - (word)start > GC_OB_MAX_STACK_SCAN)
        start = hi - GC_OB_MAX_STACK_SCAN;
      GC_push_all_stack(start, hi);
      scanned += (word)hi - (word)start;
    }
    GC_ob_log_lo = lo;
    GC_ob_log_hi = hi;
    GC_ob_log_scanned = scanned;
    GC_ob_log_pending = TRUE;
    return scanned;
  }
#endif

