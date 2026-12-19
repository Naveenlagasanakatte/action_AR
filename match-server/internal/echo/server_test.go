package echo

import (
	"bytes"
	"context"
	"net"
	"testing"
	"time"
)

func TestUDPEchoServer_TableAndShutdown(t *testing.T) {
	srv, err := Listen("127.0.0.1:0")
	if err != nil {
		t.Fatalf("Listen failed: %v", err)
	}

	ctx, cancel := context.WithCancel(context.Background())
	errCh := make(chan error, 1)
	go func() {
		errCh <- srv.Serve(ctx)
	}()

	conn, err := net.Dial("udp", srv.Addr().String())
	if err != nil {
		cancel()
		t.Fatalf("Dial failed: %v", err)
	}
	defer conn.Close()

	cases := []struct {
		name    string
		payload []byte
	}{
		{name: "empty datagram", payload: []byte{}},
		{name: "small text", payload: []byte("lightwars-ping")},
		{name: "max 1500 byte datagram", payload: bytes.Repeat([]byte{0xAB}, MaxDatagramBytes)},
	}

	recvBuf := make([]byte, MaxDatagramBytes+64)
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			_ = conn.SetDeadline(time.Now().Add(2 * time.Second))
			if _, err := conn.Write(tc.payload); err != nil {
				t.Fatalf("Write failed: %v", err)
			}
			n, err := conn.Read(recvBuf)
			if err != nil {
				t.Fatalf("Read failed: %v", err)
			}
			if !bytes.Equal(recvBuf[:n], tc.payload) {
				t.Fatalf("echo mismatch: got %d bytes, want %d bytes", n, len(tc.payload))
			}
		})
	}

	// Verify graceful shutdown
	cancel()
	select {
	case serveErr := <-errCh:
		if serveErr != nil {
			t.Fatalf("Serve returned unexpected error on shutdown: %v", serveErr)
		}
	case <-time.After(2 * time.Second):
		t.Fatalf("Serve did not exit cleanly after context cancellation")
	}
}
