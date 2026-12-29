//go:build !windows

package results

import (
	"errors"
	"os"
	"syscall"
)

// syncDir flushes the parent directory entry after link/rename on POSIX systems.
// Unsupported filesystems (EINVAL/EROFS/EBADF/ENOTSUP) degrade safely without
// losing an already-persisted result file.
func syncDir(dir string) error {
	f, err := os.Open(dir)
	if err != nil {
		return err
	}
	syncErr := f.Sync()
	closeErr := f.Close()
	if syncErr != nil {
		if errors.Is(syncErr, syscall.EINVAL) ||
			errors.Is(syncErr, syscall.EROFS) ||
			errors.Is(syncErr, syscall.EBADF) ||
			errors.Is(syncErr, syscall.ENOTSUP) {
			return closeErr
		}
		return syncErr
	}
	return closeErr
}
