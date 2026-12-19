package clocksync

import "math"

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
	if rttNs <= 0 {
		return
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
	return clientTimestampNs + e.BestOffsetNs()
}
