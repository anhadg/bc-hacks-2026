#!/usr/bin/env python3
"""Break down where aim and target-selection points are lost, by situation.

Usage: python tools/analyze_losses.py <bench label>   (after `python tools/bench.py --label <label>`)
Buckets: start (first 10 frames), occlusion (7-8.5 s, medium/hard), pref_dropout (preferred target
not detected this frame), disabled/estop, normal_<difficulty>. Points are averaged per scenario.
"""
import csv,math,sys,collections
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
def wrap(a): return (a+math.pi)%(2*math.pi)-math.pi
label=sys.argv[1]
agg=collections.defaultdict(lambda:[0,0.0,0.0])  # count, aim loss, select loss
for diff in ['easy','medium','hard']:
  for seed in range(1,11):
    d=ROOT/f'runs/scenarios/{diff}_{seed}'; c=list(csv.DictReader(open(ROOT/f'runs/{label}/{diff}_{seed}/commands.csv')))
    t=list(csv.DictReader(open(d/'ground_truth.csv'))); o=list(csv.DictReader(open(d/'observations.csv')))
    for i,(C,T,O) in enumerate(zip(c,t,o)):
      err=math.hypot(wrap(float(C['command_launcher_yaw_rad'])-float(T['ideal_yaw_rad'])),float(C['command_launcher_pitch_rad'])-float(T['ideal_pitch_rad']))
      ids=[int(float(O[f'target_{j}_track_id'])) for j in range(4) if O[f'target_{j}_valid'] in('1',)]
      pref=int(T['preferred_track_id']); sel=int(C['selected_track_id'])
      ss=1 if sel==pref and sel in ids else (0.4 if sel in ids else 0)
      t_=float(O['timestamp_s'])
      if i<10: k='start'
      elif diff!='easy' and 7<=t_<8.5: k='occlusion'
      elif pref not in ids: k='pref_dropout'
      elif C['controller_state'] in('DISABLED','SAFE_STOP'): k='disabled/estop'
      else: k='normal_'+diff
      a=agg[k]; a[0]+=1; a[1]+=1-math.exp(-err/0.18); a[2]+=1-ss
N=30*600
print(f"{'bucket':16s} frames  aimLoss(pts) selLoss(pts)  meanAimLossPerFrame")
for k,(n,al,sl) in sorted(agg.items()):
  print(f"{k:16s} {n:6d}  {20*al/N*3:8.3f}   {15*sl/N*3:8.3f}    {al/n:.4f}")
