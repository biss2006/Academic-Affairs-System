export interface CalendarEvent {
  id: string;
  academicTermId: string;
  title: string;
  kind: number | string;
  startsOn: string;
  endsOn?: string;
  reminderDays: number;
  audienceRoles: string[];
  description?: string;
  isEnabled: boolean;
}
