// Korean/English/Japanese glossary. Add each episode's terms whenever a post is written.
// post is the id (file name) of the post that covers the term.
export interface Term {
  en: string;
  ko: string;
  ja: string;
  meaning: string;
  post?: string;
}

export const glossary: Term[] = [
  {
    en: 'Hitstop (hit pause)',
    ko: '히트스톱',
    ja: 'ヒットストップ',
    meaning: 'A short freeze at the moment an attack connects, used to give the hit weight.',
    post: 'hitstop',
  },
  {
    en: 'Hitbox',
    ko: '히트박스 (공격 판정)',
    ja: '攻撃判定',
    meaning: 'The region an attack can hit with. It exists only during the active frames.',
    post: 'hitstop',
  },
  {
    en: 'Hurtbox',
    ko: '허트박스 (피격 판정)',
    ja: 'やられ判定',
    meaning: 'The region where a character can be hit.',
    post: 'hitstop',
  },
  {
    en: 'Startup / active / recovery',
    ko: '선딜 / 지속 / 후딜',
    ja: '発生 / 持続 / 硬直',
    meaning: 'The three phases of an attack, counted in frames: before the hitbox appears, while it is out, and after it is gone.',
    post: 'hitstop',
  },
  {
    en: 'Fixed timestep',
    ko: '고정 시간 간격',
    ja: '固定タイムステップ',
    meaning: 'Advancing the simulation by the same amount of time every tick, so the result does not depend on the frame rate.',
  },
];
