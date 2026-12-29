package clocksync

import "math"

// MaxReasonableRTTNs bounds accepted clock-sync RTT samples to 2 seconds.
const MaxReasonableRTTNs int64 = 2_000_000_000

// Estimator tracks RTT and client-to-server clock offset using the minimum-RTT sample of the last 10.
type Estimator struct {
	samples       [10]sample
	count         int
	head          int
	SmoothedRTTMs float64
}

type sample struct {
	rttMs    float64
	offsetNs int64 // serverNs - clientNs
}

func (e *Estimator) RecordSample(clientSentNs, serverRecvNs, rttNs int64) {
	_ = e.TryRecordSample(clientSentNs, serverRecvNs, rttNs)
}

// TryRecordSample validates timestamps and RTT bounds before updating the estimator.
func (e *Estimator) TryRecordSample(clientSentNs, serverRecvNs, rttNs int64) bool {
	if clientSentNs <= 0 || serverRecvNs <= 0 || rttNs <= 0 || rttNs > MaxReasonableRTTNs {
		return false
	}
	rttMs := float64(rttNs) / 1e6
	if e.SmoothedRTTMs == 0 {
		e.SmoothedRTTMs = rttMs
	} else {
		e.SmoothedRTTMs = e.SmoothedRTTMs*0.875 + rttMs*0.125
	}

	oneWayNs := rttNs / 2
	offset := serverRecvNs - oneWayNs - clientSentNs
	e.samples[e.head] = sample{rttMs: rttMs, offsetNs: offset}
	e.head = (e.head + 1) % len(e.samples)
	if e.count < len(e.samples) {
		e.count++
	}
	return true
}

func (e *Estimator) HasSamples() bool {
	return e.count > 0
}

func (e *Estimator) BestOffsetNs() int64 {
	if e.count == 0 {
		return 0
	}
	bestRTT := math.MaxFloat64
	var bestOffset int64
	for i := 0; i < e.count; i++ {
		if e.samples[i].rttMs < bestRTT {
			bestRTT = e.samples[i].rttMs
			bestOffset = e.samples[i].offsetNs
		}
	}
	return bestOffset
}

func (e *Estimator) ToServerTimeNs(clientTimestampNs int64) int64 {
	if e.count == 0 {
		return clientTimestampNs
	}
	return clientTimestampNs + e.BestOffsetNs()
}

// ToServerTimeMsOrFallback converts a client timestamp to server ms only when a valid
// clock-sync sample exists; otherwise it safely returns fallbackServerMs without rewinding.
func (e *Estimator) ToServerTimeMsOrFallback(clientTimestampNs uint64, fallbackServerMs int64) int64 {
	if e.count == 0 || clientTimestampNs == 0 || clientTimestampNs > math.MaxInt64 {
		return fallbackServerMs
	}
	return (int64(clientTimestampNs) + e.BestOffsetNs()) / 1_000_000
}
