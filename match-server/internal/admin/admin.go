package admin

import (
	"fmt"
	"net/http"
	"net/http/pprof"
	"runtime"
	"sync/atomic"
)

type Metrics struct {
	Ready                atomic.Bool
	ActiveRooms          atomic.Int64
	ActiveSess           atomic.Int64
	SkippedTicks         atomic.Int64
	PacketsIn            atomic.Int64
	PacketsOut           atomic.Int64
	ResultsPosted        atomic.Int64
	ResultsFailed        atomic.Int64
	ResultsRejected      atomic.Int64
	DroppedInbox         atomic.Int64
	DroppedOutEvents     atomic.Int64
	OutboundQueueFull    atomic.Int64
	ReliableRetransmits  atomic.Int64
	ReliableAcked        atomic.Int64
	ReliableExpired      atomic.Int64
	InvalidRequests      atomic.Int64
	ClockSamplesAccepted atomic.Int64
	ClockSamplesRejected atomic.Int64
}

func NewMux(m *Metrics, enablePprof bool) *http.ServeMux {
	mux := http.NewServeMux()
	mux.HandleFunc("/healthz", func(w http.ResponseWriter, r *http.Request) {
		w.WriteHeader(http.StatusOK)
		_, _ = w.Write([]byte("ok"))
	})
	mux.HandleFunc("/readyz", func(w http.ResponseWriter, r *http.Request) {
		if !m.Ready.Load() {
			http.Error(w, "not ready", http.StatusServiceUnavailable)
			return
		}
		w.WriteHeader(http.StatusOK)
		_, _ = w.Write([]byte("ready"))
	})
	mux.HandleFunc("/metrics", func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "text/plain; version=0.0.4")
		_, _ = fmt.Fprintf(w,
			"lightwars_active_rooms %d\nlightwars_active_sessions %d\nlightwars_skipped_ticks_total %d\n"+
				"lightwars_packets_in_total %d\nlightwars_packets_out_total %d\n"+
				"lightwars_results_posted_total %d\nlightwars_results_failed_total %d\n"+
				"lightwars_results_rejected_total %d\n"+
				"lightwars_dropped_inbox_total %d\nlightwars_dropped_out_events_total %d\n"+
				"lightwars_outbound_queue_full_total %d\nlightwars_reliable_retransmits_total %d\n"+
				"lightwars_reliable_acked_total %d\nlightwars_reliable_expired_total %d\n"+
				"lightwars_invalid_requests_total %d\nlightwars_clock_samples_accepted_total %d\n"+
				"lightwars_clock_samples_rejected_total %d\n"+
				"go_goroutines %d\n",
			m.ActiveRooms.Load(), m.ActiveSess.Load(), m.SkippedTicks.Load(),
			m.PacketsIn.Load(), m.PacketsOut.Load(),
			m.ResultsPosted.Load(), m.ResultsFailed.Load(),
			m.ResultsRejected.Load(),
			m.DroppedInbox.Load(), m.DroppedOutEvents.Load(),
			m.OutboundQueueFull.Load(), m.ReliableRetransmits.Load(),
			m.ReliableAcked.Load(), m.ReliableExpired.Load(),
			m.InvalidRequests.Load(), m.ClockSamplesAccepted.Load(),
			m.ClockSamplesRejected.Load(),
			runtime.NumGoroutine(),
		)
	})
	if enablePprof {
		mux.HandleFunc("/debug/pprof/", pprof.Index)
		mux.HandleFunc("/debug/pprof/cmdline", pprof.Cmdline)
		mux.HandleFunc("/debug/pprof/profile", pprof.Profile)
		mux.HandleFunc("/debug/pprof/symbol", pprof.Symbol)
		mux.HandleFunc("/debug/pprof/trace", pprof.Trace)
	}
	return mux
}
