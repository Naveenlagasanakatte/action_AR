package main

import (
	"context"
	"log"
	"os"
	"os/signal"
	"syscall"

	"github.com/lightwars/lightwars/match-server/internal/echo"
)

func main() {
	addr := os.Getenv("UDP_ADDR")
	if addr == "" {
		addr = ":7777"
	}

	srv, err := echo.Listen(addr)
	if err != nil {
		log.Fatalf("failed to bind UDP %s: %v", addr, err)
	}

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	log.Printf("match-server UDP echo listening on %s", srv.Addr().String())
	if err := srv.Serve(ctx); err != nil {
		log.Fatalf("server exited with error: %v", err)
	}
	log.Println("match-server stopped cleanly")
}
