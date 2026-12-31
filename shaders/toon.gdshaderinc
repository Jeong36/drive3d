// 애니메이션처럼 밝은 면, 중간 면, 그늘로 나뉘는 빛. 경계는 살짝 부드럽다.
float toon_ramp(float x) {
	return 0.42 * smoothstep(0.06, 0.16, x) + 0.58 * smoothstep(0.42, 0.56, x);
}
