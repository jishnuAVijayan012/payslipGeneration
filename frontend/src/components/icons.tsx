import { SvgIcon, type SvgIconProps } from '@mui/material';

/** Outline icons copied from the approved prototype (24px grid, 1.8 stroke). */
const P = {
  logo: <><path d="M6 3h9l4 4v14H6z" /><path d="M14 3v5h5M9 13h7M9 17h5" /></>,
  dash: <><rect x="3" y="3" width="8" height="8" rx="2" /><rect x="13" y="3" width="8" height="5" rx="2" /><rect x="13" y="10" width="8" height="11" rx="2" /><rect x="3" y="13" width="8" height="8" rx="2" /></>,
  wiz: <><path d="M5 19 17 7" /><path d="m15 5 4 4" /><path d="M6 5v3M4.5 6.5h3M19 15v3M17.5 16.5h3" /></>,
  users: <><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20c0-3.6 2.9-6 6.5-6s6.5 2.4 6.5 6" /><circle cx="17" cy="9" r="2.5" /><path d="M17 14c2.6 0 4.5 1.8 4.5 4.5" /></>,
  log: <><path d="M12 7v5l3 2" /><circle cx="12" cy="12" r="9" /></>,
  set: <><path d="M10.4 5.2 L10.7 2.5 L13.3 2.5 L13.6 5.2 L15.7 6.0 L17.8 4.4 L19.6 6.2 L18.0 8.3 L18.8 10.4 L21.5 10.7 L21.5 13.3 L18.8 13.6 L18.0 15.7 L19.6 17.8 L17.8 19.6 L15.7 18.0 L13.6 18.8 L13.3 21.5 L10.7 21.5 L10.4 18.8 L8.3 18.0 L6.2 19.6 L4.4 17.8 L6.0 15.7 L5.2 13.6 L2.5 13.3 L2.5 10.7 L5.2 10.4 L6.0 8.3 L4.4 6.2 L6.2 4.4 L8.3 6.0z" /><circle cx="12" cy="12" r="3.2" /></>,
  up: <><path d="M12 16V4M7 9l5-5 5 5" /><path d="M4 16v4h16v-4" /></>,
  sel: <><circle cx="12" cy="8" r="4" /><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7" /></>,
  pen: <><path d="M4 20h4L19 9l-4-4L4 16z" /><path d="m13 7 4 4" /></>,
  save: <><path d="M5 4h11l3 3v13H5z" /><path d="M8 4v5h7V4" /><path d="M8 20v-6h8v6" /></>,
  det: <><rect x="4" y="3" width="16" height="18" rx="2" /><path d="M8 8h8M8 12h8M8 16h5" /></>,
};

/** Red PDF document icon (shown under a Generated payslip to download it again). */
export function PdfIcon(props: SvgIconProps) {
  return (
    <SvgIcon {...props} viewBox="0 0 24 24">
      <path d="M6 2.5h8.5L19.5 7.5V20a1.5 1.5 0 0 1-1.5 1.5H6A1.5 1.5 0 0 1 4.5 20V4A1.5 1.5 0 0 1 6 2.5z" fill="#fff" stroke="#e5484d" strokeWidth="1.6" strokeLinejoin="round" />
      <path d="M14.5 2.5v5h5" fill="none" stroke="#e5484d" strokeWidth="1.6" strokeLinejoin="round" />
      <path d="M8 17.5c2.5-2.2 3.6-5 3.6-7.6 0-1-.8-1.2-1.1-.5-.5 1.4.8 4.2 3.4 5.6 1.4.7 2.6.4 2.4-.4-.3-.9-3.6-.5-6.2.6-1.1.5-1.8 1.4-2.1 2.3z" fill="none" stroke="#e5484d" strokeWidth="1.1" strokeLinejoin="round" strokeLinecap="round" />
    </SvgIcon>
  );
}

export type IconName = keyof typeof P;

export function PIcon({ name, ...rest }: { name: IconName } & SvgIconProps) {
  return (
    <SvgIcon {...rest} viewBox="0 0 24 24" sx={{ fill: 'none', stroke: 'currentColor', strokeWidth: 1.8, strokeLinecap: 'round', strokeLinejoin: 'round', ...rest.sx }}>
      {P[name]}
    </SvgIcon>
  );
}
