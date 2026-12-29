//go:build windows

package results

// syncDir is a safe no-op on Windows because os.File.Sync on a directory
// descriptor is unsupported by the Windows API (returns ERROR_INVALID_HANDLE /
// access denied). Individual temp files are still flushed with File.Sync before
// atomic link/rename.
func syncDir(_ string) error {
	return nil
}
