package netsim

import (
	"math/rand"
	"sync"
	"time"
)

type Config struct {
	LossProb      float64
	DuplicateProb float64
	ReorderProb   float64
	BaseDelay     time.Duration
	Jitter        time.Duration
}

// Pipe simulates loss, delay, jitter, duplication, and reordering in-process (no root/netem required).
type Pipe struct {
	mu      sync.Mutex
	cfg     Config
	rng     *rand.Rand
	delayed [][]byte
}

func NewPipe(cfg Config, seed int64) *Pipe {
	return &Pipe{cfg: cfg, rng: rand.New(rand.NewSource(seed))}
}

func (p *Pipe) Deliver(pkt []byte, sink func([]byte)) {
	p.mu.Lock()
	defer p.mu.Unlock()

	if p.rng.Float64() < p.cfg.LossProb {
		return
	}
	cp := make([]byte, len(pkt))
	copy(cp, pkt)

	if p.rng.Float64() < p.cfg.ReorderProb && len(p.delayed) > 0 {
		prev := p.delayed[0]
		p.delayed[0] = cp
		sink(prev)
		return
	}
	if p.rng.Float64() < p.cfg.DuplicateProb {
		sink(cp)
	}
	if p.cfg.BaseDelay > 0 {
		delay := p.cfg.BaseDelay
		if p.cfg.Jitter > 0 {
			delay += time.Duration(p.rng.Int63n(int64(p.cfg.Jitter)))
		}
		time.AfterFunc(delay, func() { sink(cp) })
		return
	}
	sink(cp)
}
