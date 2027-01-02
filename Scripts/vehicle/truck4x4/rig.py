"""The 4x4's underside: which shell is which, and how each moves. pose(left front, right front, left rear, right rear, steer)."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

import meshlib as ml

m = ml.mesh(ml.load('VTruck4x4P'), '4X4undercarriage_LOD0')

FRONT_Z, REAR_Z = 1.43, -1.425
TRACK = 1.197
AXLE_Y = 0.64
KING = 0.98

def ids(text):
    return [int(s) for s in text.split()]

ROLES = {
    'frontAxle': ids('34 16 74 158 159 169 175 170 173 167 148 142 119 123 89 84 87 82 53 54 57 58 189 195 111 118 138 140 145 147 152 160 177 179 149 150 178 180'),
    'rearAxle': ids('35 15 76 126 27 121 122 141 146 86 77 80 79 55 52 56 59 188 194 104 117 137 139 143 144 151 161 165 176 162 164 181 184 154 155 157 168 171 172 174'),
    'knuckleL': ids('120 38 61'), 'knuckleR': ids('124 36 64'),
    'tie': ids('30'),
    'drag': ids('156 51 49 63 125 48 62 50 166'),
    'springFL': ids('31 185 187'), 'springFR': ids('33 191 196'),
    'springRL': ids('29 186 190'), 'springRR': ids('32 192 193'),
    'shockFL': ids('6'), 'shockFR': ids('5'), 'shockRL': ids('7'), 'shockRR': ids('4'),
    'armFL': ids('44'), 'armFR': ids('46'), 'armRL': ids('43'), 'armRR': ids('45'),
    'shaftFront': ids('100 40 41 97 101 134 135 136 98 99 28 42'),
    'shaftRear': ids('133 67 39 47'),
    'exhaust': ids('2 3 10 11 12 13 23 25 128 130 131 132 17 18 19 20 73 75 153 163 182 183'),
}

def rot(axis, degrees):
    axis = np.array(axis, float); axis /= np.linalg.norm(axis)
    a = np.radians(degrees); x, y, z = axis
    K = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) + np.sin(a) * K + (1 - np.cos(a)) * K @ K

def between(a, b):
    a = a / np.linalg.norm(a); b = b / np.linalg.norm(b)
    c = np.cross(a, b); s = np.linalg.norm(c)
    if s < 1e-9: return np.eye(3)
    return rot(c, np.degrees(np.arctan2(s, a @ b)))

def pose(left_f, right_f, left_r, right_r, steer):
    def axle(left, right, z):
        heave = (left + right) / 2
        lean = np.degrees(np.arctan2(right - left, 2 * TRACK))
        R = rot((0, 0, 1), lean)                 # positive about forward lifts the right
        pivot = np.array((0, AXLE_Y, z))
        return lambda p: (p - pivot) @ R.T + pivot + (0, heave, 0)
    front, rear = axle(left_f, right_f, FRONT_Z), axle(left_r, right_r, REAR_Z)
    turn = rot((0, 1, 0), steer)
    def arm_shift(side):                           # what the knuckle's arm end moves
        arm = np.array((-side * 0.2, 0, 0.26))
        return turn @ arm - arm
    def king(side): return np.array((side * KING, AXLE_Y, FRONT_Z))
    def knuckle(side):
        return lambda p: front((p - king(side)) @ turn.T + king(side))
    def span(p, high):
        near = np.array((-0.78, high, 1.69)); far = np.array((0.78, high, 1.69))
        a = knuckle(-1)(near[None])[0]; b = knuckle(1)(far[None])[0]
        aim = between(far - near, b - a); k = np.linalg.norm(b - a) / np.linalg.norm(far - near)
        return (p * (k, 1, 1) - near * (k, 1, 1)) @ aim.T + a
    def link(p, a0, b0, a, b, split):
        R = between(b0 - a0, b - a)
        t = (p - a0) @ (b0 - a0) / ((b0 - a0) @ (b0 - a0))
        return np.where((t > split)[:, None], (p - b0) @ R.T + b, (p - a0) @ R.T + a)
    def one(x): return x[None, :]
    def moved(role, p):
        side = -1 if role.endswith('L') else 1
        f = role[-2:-1] == 'F'
        if role == 'frontAxle': return front(p)
        if role == 'rearAxle': return rear(p)
        if role.startswith('knuckle'): return knuckle(side)(p)
        if role == 'tie': return span(p, 0.54)
        if role == 'drag': return span(p, 0.65)
        if role.startswith('spring'):
            z = FRONT_Z if f else REAR_Z
            ends = (0.81, 1.95) if f else (-1.95, -0.81)
            at = np.array((side * 0.51, 0.77, z))
            rise = (front if f else rear)(one(at))[0] - at
            end = np.where(p[:, 2] > z, ends[1], ends[0])
            w = np.clip(1 - ((p[:, 2] - z) / (end - z)) ** 2, 0, 1)
            return p + w[:, None] * rise
        if role.startswith('shock'):
            a = np.array((side * 0.72, 1.60, 1.11 if f else -1.11)); b = np.array((side * 0.86, 0.79, 1.46 if f else -1.46))
            return link(p, a, b, a, (front if f else rear)(one(b))[0], 0.72)
        if role.startswith('arm'):
            a = np.array((side * 0.34, 0.94, 0.17 if f else -0.17)); b = np.array((side * 0.61, 0.63, 1.25 if f else -1.25))
            return link(p, a, b, a, (front if f else rear)(one(b))[0], 0.5)
        if role == 'shaftRear':
            a = np.array((0, 0.835, -0.68)); b = np.array((0, 0.83, -0.94))
            return link(p, a, b, a, rear(one(b))[0], 0.6)
        return p
    return moved

def posed(values):
    move = pose(*values)
    v = m['v'].copy()
    for role, pieces in ROLES.items():
        used = np.unique(m['t'][np.isin(m['lab'], pieces)])
        v[used] = move(role, m['v'][used])
    return v
