import { HttpContextToken } from '@angular/common/http';
export const REQUEST_TIMEOUT = new HttpContextToken<number>(() => 35000);
