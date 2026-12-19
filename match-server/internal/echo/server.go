package echo

import (
	"context"
	"errors"
	"net"
	"sync"
	"time"
)

const MaxDatagramBytes = 1500

// Server runs a bounded-buffer UDP echo loop (Phase 1 placeholder for the Phase 8 protocol).
type Server struct {
	conn net.PacketConn
}

func Listen(addr string) (*Server, error) {
	conn, err := net.ListenPacket("udp", addr)
	if err != nil {
		return nil, err
	}
	return &Server{conn: conn}, nil
}

func (s *Server) Addr() net.Addr {
	return s.conn.LocalAddr()
}

// Serve runs until ctx is cancelled, closing the socket cleanly without leaking goroutines.
func (s *Server) Serve(ctx context.Context) error {
	var wg sync.WaitGroup
	wg.Add(1)
	go func() {
		defer wg.Done()
		<-ctx.Done()
		_ = s.conn.Close()
	}()

	buf := make([]byte, MaxDatagramBytes)
	for {
		_ = s.conn.SetReadDeadline(time.Now().Add(250 * time.Millisecond))
		n, peer, err := s.conn.ReadFrom(buf)
		if err != nil {
			var ne net.Error
			if errors.As(err, &ne) && ne.Timeout() {
				if ctx.Err() != nil {
					wg.Wait()
					return nil
				}
				continue
			}
			if ctx.Err() != nil || errors.Is(err, net.ErrClosed) {
				wg.Wait()
				return nil
			}
			wg.Wait()
			return err
		}

		if _, writeErr := s.conn.WriteTo(buf[:n], peer); writeErr != nil {
			if ctx.Err() != nil || errors.Is(writeErr, net.ErrClosed) {
				wg.Wait()
				return nil
			}
			wg.Wait()
			return writeErr
		}
	}
}
