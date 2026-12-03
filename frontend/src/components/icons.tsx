import { SvgIcon, type SvgIconProps } from '@mui/material';

/** Outline icons copied from the approved prototype (24px grid, 1.8 stroke). */
const P = {
  logo: <><path d="M6 3h9l4 4v14H6z" /><path d="M14 3v5h5M9 13h7M9 17h5" /></>,
  dash: <><rect x="3" y="3" width="8" height="8" rx="2" /><rect x="13" y="3" width="8" height="5" rx="2" /><rect x="13" y="10" width="8" height="11" rx="2" /><rect x="3" y="13" width="8" height="8" rx="2" /></>,
  wiz: <><path d="M5 19 17 7" /><path d="m15 5 4 4" /><path d="M6 5v3M4.5 6.5h3M19 15v3M17.5 16.5h3" /></>,
  users: <><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6" /><circle cx="17" cy="9" r="2.5" /><path d="M17 14c2.6 0 4.5 1.8 4.5 4.5" /></>,
  log: <><path d="M12 7v5l3 2" /><circle cx="12" cy="12" r="9" /></>,
  set: <><path d="M12.8 14.5L14.2 14.7L14.2 16.3L12.8 16.5L12.3 17.8L13.1 19.0L12.0 20.1L10.8 19.3L9.5 19.8L9.3 21.2L7.7 21.2L7.5 19.8L6.2 19.3L5.0 20.1L3.9 19.0L4.7 17.8L4.2 16.5L2.8 16.3L2.8 14.7L4.2 14.5L4.7 13.2L3.9 12.0L5.0 10.9L6.2 11.7L7.5 11.2L7.7 9.8L9.3 9.8L9.5 11.2L10.8 11.7L12.0 10.9L13.1 12.0L12.3 13.2z" /><circle cx="8.5" cy="15.5" r="1.9" /><path d="M19.9 7.2L21.1 7.4L21.1 8.6L19.9 8.8L19.5 9.8L20.2 10.8L19.3 11.7L18.3 11.0L17.3 11.4L17.1 12.6L15.9 12.6L15.7 11.4L14.7 11.0L13.7 11.7L12.8 10.8L13.5 9.8L13.1 8.8L11.9 8.6L11.9 7.4L13.1 7.2L13.5 6.2L12.8 5.2L13.7 4.3L14.7 5.0L15.7 4.6L15.9 3.4L17.1 3.4L17.3 4.6L18.3 5.0L19.3 4.3L20.2 5.2L19.5 6.2z" /><circle cx="16.5" cy="8" r="1.4" /></>,
  up: <><path d="M12 16V4M7 9l5-5 5 5" /><path d="M4 16v4h16v-4" /></>,
  sel: <><circle cx="12" cy="8" r="4" /><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7" /></>,
  pen: <><path d="M4 20h4L19 9l-4-4L4 16z" /><path d="m13 7 4 4" /></>,
  save: <><path d="M5 4h11l3 3v13H5z" /><path d="M8 4v5h7V4" /><path d="M8 20v-6h8v6" /></>,
  det: <><rect x="4" y="3" width="16" height="18" rx="2" /><path d="M8 8h8M8 12h8M8 16h5" /></>,
};

export type IconName = keyof typeof P;

export function PIcon({ name, ...rest }: { name: IconName } & SvgIconProps) {
  return (
    <SvgIcon {...rest} viewBox="0 0 24 24" sx={{ fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round', ...rest.sx }}>
      {P[name]}
    </SvgIcon>
  );
}
