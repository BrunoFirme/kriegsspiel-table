vec3 to_linear(vec3 c) {
	c = clamp(c, vec3(0.0), vec3(1.0));
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

vec2 hash2(vec2 p) {
	return vec2(hash(p), hash(p + vec2(17.31, 41.97)));
}

vec2 next_corner(vec2 i) {
	return floor(i + 1.5);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 j = next_corner(i);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(vec2(j.x, i.y)), u.x), mix(hash(vec2(i.x, j.y)), hash(j), u.x), u.y);
}

vec3 texel_of(vec2 cell) {
	ivec2 c = clamp(ivec2(cell), ivec2(0), ivec2(cells) - 1);
	return round(texelFetch(kinds, c, 0).rgb * 255.0);
}

int kind_of(vec2 cell) {
	return int(texel_of(cell).r);
}

int held_of(vec2 cell, out float hold) {
	vec4 texel = texelFetch(kinds, clamp(ivec2(cell), ivec2(0), ivec2(cells) - 1), 0);
	hold = texel.a > 0.0 ? texel.a : 1.0;
	return int(round(texel.r * 255.0));
}

float steps_at(vec2 at) {
	return textureLod(edges, clamp(at / cells, vec2(0.0), vec2(1.0)), 0.0).r;
}

float distance_at(vec2 uv) {
	vec2 q = uv * cells - 0.5;
	vec2 i = floor(q);
	vec2 f = q - i;
	vec2 b = 1.0 - f;
	vec2 first = b * b * b / 6.0;
	vec2 second = (4.0 - 6.0 * f * f + 3.0 * f * f * f) / 6.0;
	vec2 third = (4.0 - 6.0 * b * b + 3.0 * b * b * b) / 6.0;
	vec2 last = f * f * f / 6.0;
	vec2 near = first + second;
	vec2 far = third + last;
	vec2 at = i - 0.5 + second / near;
	vec2 to = i + 1.5 + last / far;
	float steps = near.y * (near.x * steps_at(at) + far.x * steps_at(vec2(to.x, at.y))) + far.y * (near.x * steps_at(vec2(at.x, to.y)) + far.x * steps_at(to));
	return max(0.0, steps * 255.0 / EDGE_STEPS - 0.5) * cell_world;
}

vec4 edge_shares(float past) {
	vec4 d = past - vec4(-1.0, 0.0, 1.0, 2.0);
	vec4 inside = max(EDGE_REACH * EDGE_REACH - d * d, 0.0) * EDGE_FALL;
	return exp(-EDGE_REACH * EDGE_REACH * EDGE_FALL) * (exp(inside) - 1.0 - inside);
}

vec3 texel_for(vec2 uv, int kind) {
	vec2 g = uv * cells - 0.5;
	vec2 base = floor(g);
	vec4 across = edge_shares(g.x - base.x);
	vec4 down = edge_shares(g.y - base.y);
	vec3 seen[EDGE_CELLS];
	float score[EDGE_CELLS];
	int found = 0;
	int best = 0;
	for (int j = -1; j <= 2; j++) {
		for (int i = -1; i <= 2; i++) {
			vec2 c = base + vec2(float(i), float(j));
			vec3 texel = texel_of(c);
			if (int(texel.r) != kind) continue;
			int at = 0;
			while (at < found && seen[at] != texel) at++;
			if (at == found) {
				seen[at] = texel;
				score[at] = 0.0;
				found++;
			}
			score[at] += across[i + 1] * down[j + 1];
			if (score[at] > score[best]) best = at;
		}
	}
	return found > 0 ? seen[best] : texel_of(floor(clamp(uv, vec2(0.0), vec2(1.0)) * cells));
}

int kind_at(vec2 uv, out float border, out float margin, out int beside) {
	vec2 g = uv * cells - 0.5;
	vec2 base = floor(g);
	vec4 across = edge_shares(g.x - base.x);
	vec4 down = edge_shares(g.y - base.y);
	float score[KINDS];
	for (int k = 0; k < KINDS; k++) score[k] = 0.0;
	for (int j = -1; j <= 2; j++) {
		for (int i = -1; i <= 2; i++) {
			float hold;
			int k = held_of(base + vec2(float(i), float(j)), hold);
			score[clamp(k, 0, KINDS - 1)] += across[i + 1] * down[j + 1] * hold;
		}
	}
	int best = 0;
	float most = -1.0;
	for (int k = 0; k < KINDS; k++) {
		if (score[k] > most) { most = score[k]; best = k; }
	}
	float next = 0.0;
	beside = best;
	for (int k = 0; k < KINDS; k++) {
		if (k != best && score[k] > next) { next = score[k]; beside = k; }
	}
	margin = (most - next) / max(most + next, 1e-4);
	border = distance_at(uv);
	return best;
}
