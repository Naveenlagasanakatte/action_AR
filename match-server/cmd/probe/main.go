package main

import (
	"flag"
	"fmt"
	"net"
	"os"
	"time"

	"github.com/lightwars/lightwars/match-server/internal/proto"
)

func main() {
	addr := flag.String("addr", "127.0.0.1:7777", "match-server UDP address")
	flag.Parse()

	conn, err := net.Dial("udp", *addr)
	if err != nil {
		fmt.Fprintf(os.Stderr, "dial error: %v\n", err)
		os.Exit(1)
	}
	defer conn.Close()

	_ = conn.SetDeadline(time.Now().Add(3 * time.Second))
	t0 := time.Now()
	pkt := proto.AppendPing(make([]byte, 0, 64), proto.Header{Seq: 1}, proto.Ping{ClientTimeNs: uint64(t0.UnixNano())})
	if _, err := conn.Write(pkt); err != nil {
		fmt.Fprintf(os.Stderr, "write error: %v\n", err)
		os.Exit(1)
	}

	buf := make([]byte, proto.MaxDatagram)
	n, err := conn.Read(buf)
	if err != nil {
		fmt.Fprintf(os.Stderr, "read error: %v\n", err)
		os.Exit(1)
	}
	h, err := proto.DecodeHeader(buf[:n])
	if err != nil || h.Type != proto.MsgPong {
		fmt.Fprintf(os.Stderr, "unexpected reply: err=%v type=%d\n", err, h.Type)
		os.Exit(1)
	}
	fmt.Printf("Pong received from %s in %s\n", *addr, time.Since(t0))
}
