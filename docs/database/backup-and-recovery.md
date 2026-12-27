# Backup and recovery

[Database guide](README.md) · DAT-004 · DAT-005 · DAT-007

## Proposed targets for review

| Objective | Starting point |
| --- | --- |
| Maximum acceptable data loss (RPO) | 15 minutes |
| Maximum time to restore service (RTO) | 4 hours from disruption to verified reopening |
| Database backups | Automated, encrypted, point-in-time recovery with 35 days of retention |
| Exercises | Quarterly and before the live migration |

Validate costs, business tolerance and achievable restore times before committing. Database recovery alone cannot recover deleted files, reverse external collections or re-establish trust in identity sessions. Include protected file versions, signing and encryption keys, configuration and a protected record of deletions since the restore point in the recovery design.

## Restore rehearsal

1. Record the incident time and last known good point. Stop affected writes, external sends and collection scheduling. Use agreed reception continuity procedures.
2. Restore into an isolated environment. Verify network restrictions and prevent restored workers from contacting live providers. Recover identity and business records to compatible points and check file references and key availability.
3. Apply deletion and revocation records that postdate the backup. Invalidate uncertain sessions. Verify that deleted users remain absent and revoked staff cannot regain access.
4. Reconcile provider events and pending charges against GoCardless before restarting any scheduler. Review credits, booking capacity, outbox delivery, visits and outstanding uploads. Do not blindly replay external effects.
5. Test sign-in, booking, scanner and reception workflows. Verify private document access with positive and negative checks. Obtain operational sign-off and resume one writer per workflow.
6. Record elapsed time, actual lost or recovered changes, missing documents, differences and named corrective actions. Repeat until targets are met. Dispose of the isolated copy under the retention policy.
