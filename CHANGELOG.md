# Changelog

What each release changed for you, newest first. Each line is a commit's summary, linked to its full description and diff. Releases before 3.0.4 are described by their release commits.

## 5.0.13 - 2027-01-02

### Features

- Use VPNDetection 7.6.0 for database column choices and block conditions ([`507d752`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/507d752b9f8e45861ae73ec37caa0cda828af18b))

### Fixes

- Keep OnBlocked out of JSON when writing middleware options ([`d374032`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/d374032571be9fa9b29fac92686e708012a6612e))

## 5.0.12 - 2026-12-29

### Fixes

- Require VPNDetection 7.5.1: read a port in an address, refuse an @ past a host ([`2a4b34b`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/2a4b34bc46016a632e6399e0092ec2f7a6110d16))

## 5.0.11 - 2026-12-28

### Features

- Require VPNDetection 7.5.0: say how a proxy matched, cut batches by size ([`c2dcdb5`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/c2dcdb59497449b333c21b1091bd8ddd8b4934f3))

## 5.0.10 - 2026-12-27

### Fixes

- Require VPNDetection 7.4.2: log a wrong BaseUrl, and 4 more crawlers ([`2e22e17`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/2e22e175daefccfc030b43cdfdca4249b545f00f))

## 5.0.9 - 2026-12-26

### Fixes

- Require VPNDetection 7.4.1: refuse a null inside a detail, recognize 8 more crawlers ([`2037204`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/203720451319363e19397602af4606d1ed845bff))

## 5.0.8 - 2026-12-25

### Features

- Require VPNDetection 7.4.0: refuse text that is no address, report withheld agents ([`f0c267c`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/f0c267c3b99ab0aef45cdf9c753c429f8084d41e))

## 5.0.7 - 2026-12-24

### Features

- Require VPNDetection 7.3.0: log refused keys, cut long User-Agents, refuse dictionary bounds ([`13623b0`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/13623b08aa64c59235f8f89eaa10b5e7b1027167))

### Fixes

- Warnings go to the app's log unless OnWarn says otherwise ([`cbcfa93`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/cbcfa93b1208cd618478e77b17b6571198601e36))
- A blocked visitor gets 403 in an app published trimmed, not 500 ([`d7cdcaa`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/d7cdcaa28ee712f69f38baffa375ccb17caa8743))

## 5.0.6 - 2026-12-23

### Fixes

- Require VPNDetection 7.2.4: AllowBots remembers only a public address, and a warning leaves out an address's zone ([`f862b24`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/f862b24a9325895e0e961fe6995d6c92659f3ba3))

## 5.0.5 - 2026-12-22

### Fixes

- Require VPNDetection 7.2.3: one warning for private client addresses, however many ([`6beac07`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/6beac0730101e11c068b40d61c29ba1ff523d74b))

## 5.0.4 - 2026-12-20

### Fixes

- Require VPNDetection 7.2.2: a NaN bound is refused when it is built, and a redirect without a link is retried ([`178e757`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/178e757c0508c3a5a6c8d0056d7ca8ff872d7377))

## 5.0.3 - 2026-12-13

### Fixes

- Require VPNDetection 7.2.1: a cache TTL or size the client cannot hold is refused when it is built ([`8d6155e`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/8d6155e511c8e463608d8bef6fd63dd311b307e4))

## 5.0.2 - 2026-12-05

### Features

- Require VPNDetection 7.2.0: ISP Proxy IP and a spent quota's log: a `BlockCondition` can name `is_ispproxy` and `ispproxy`, and a key past its quota (a 429 `quota_exceeded`) is logged through the app's `ILogger`, or `OnError`, at most once a minute; the request still passes with the failure on `Lookup.Error` and `FailClosed` still refuses it ([`57c1ede`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/57c1ede4e8d354fb3e0eee97995da783736ebd4e))

## 5.0.1 - 2026-11-29

### Features

- Require VPNDetection 7.1.0: a capped answer raises CappedAnswerException, a `VpnDetectionException` of the same kind, so an app reading `Lookup.Error` can match it; the middleware still fails open on a capped lookup and logs it ([`4cf0a88`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/4cf0a88a38beffd99ae1adfbf9a47d562ffc7422))

## 5.0.0 - 2026-11-29

### Breaking changes

- Require VPNDetection 7.0.0: a capped lookup raises quota_exceeded and the middleware logs it: the request fails open with the error on `Lookup.Error` and no answer attached (`FailClosed` refuses it), an error is logged through the app's `ILogger` at most once a minute, `OnError` replaces that, and `IsVpn` and `Asn.Type` are nullable ([`132ff80`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/132ff80a83560cd812fc1dc79bcfa2568f24cbbe))

## 4.1.7 - 2026-11-29

### Features

- Require VPNDetection 6.8.0: an answer without is_vpn reads ([`4722edf`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/4722edf67cb579991307a6abd3d382c5b29ca503))

### Fixes

- README: the free plan's lookups, with a key and without one ([`8565e83`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/8565e83c5718f9f78c8a42911268c52ceeb76f3f))

## 4.1.6 - 2026-11-28

### Fixes

- Require VPNDetection 6.7.1: a bogon's answer reports no missing member ([`105ca9e`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/105ca9e760a831176ed936c75951335fe11792cd))

## 4.1.5 - 2026-11-27

### Features

- Require VPNDetection 6.7.0: a keyless answer without the AS's type reads ([`6f9f23a`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/6f9f23aca812140c11e91803fc5f900f69d08aae))

### Fixes

- README: a keyless app has no bot flag, AS type or bot pass ([`ce646d9`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/ce646d9df70c8c4528c972e0adecc0d79eaaba03))

## 4.1.4 - 2026-11-26

### Fixes

- Require VPNDetection 6.6.1: a condition on the verdict is no plan gap for a request that sent no agent ([`12731df`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/12731df808c5cee6df27830096baae7f1d2c9fd0))

## 4.1.3 - 2026-11-26

### Features

- Require VPNDetection 6.6.0: AllowBots sends only a crawler's User-Agent, at most four an address ([`9a8ce44`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/9a8ce447f809f2a37bab731951d612c1cde1608e))

### Fixes

- README: the verdict for a browser or script is Verdict.Not_bot ([`ee4c948`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/ee4c9483eb84206d619cc434472941286b4b3df7))

## 4.1.2 - 2026-11-25

### Fixes

- Require VPNDetection 6.5.1: its doc comments name a paid plan, the Data plan ([`e48178f`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/e48178f39b4c25c113ffec1c29738519fa9ed4b7))

## 4.1.1 - 2026-11-24

### Features

- Require VPNDetection 6.5.0: a condition on a list member matches any element ([`f1afed6`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/f1afed6637ef75e518c89268326c6c47abcabb4e))

## 4.1.0 - 2026-11-24

### Features

- Require VPNDetection 6.4.0: a visitor's user agent, AllowBots, and first_seen and last_seen read as days ([`962d5c4`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/962d5c462917b4191798d2a1e6f2ef796c337227))
- AllowBots lets a verified crawler through ([`a889b1d`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/a889b1de19c472693cffe84428aeed9cd0323c51))

## 4.0.5 - 2026-11-22

### Fixes

- Require VPNDetection 6.3.0: is_bot and bot, and an answer missing the AS's country or RPKI status refused ([`4e4b1d4`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/4e4b1d4c1aba64a1d1f03238f5bfc8da834d5006))

## 4.0.4 - 2026-11-21

### Fixes

- Require VPNDetection 6.2.2: a batch entry that cannot be read fails only its own address ([`cc019d2`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/cc019d2bf99c66050d3884e878d9962c02d14dcd))

## 4.0.3 - 2026-11-20

### Features

- Require VPNDetection 6.2.1: an answer's new members, in a block condition too ([`c1dd9d6`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/c1dd9d6e71bdcd7b33fa8613cc5fc007712537c0))

## 4.0.2 - 2026-11-19

### Fixes

- Require VPNDetection 6.1.1: re-pinned to spec 2026.11.18 ([`b4718e6`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/b4718e6429903f45f5e6dfb9ffc1ac114a1d1d52))

## 4.0.1 - 2026-11-18

### Fixes

- Require VPNDetection 6.1.0: cap_reached past a paid plan's overage cap ([`45ba995`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/45ba9959fedc626317e0bc454b743d959dd6e5ca))

## 4.0.0 - 2026-11-17

### Breaking changes

- Require VPNDetection 6.0.0: a tier, standing, format or outcome the API adds reads ([`336fcd9`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/336fcd9c029a89e0778ec209f480891c09f61af0))

## 3.0.31 - 2026-11-16

### Fixes

- Require VPNDetection 5.15.0: any AS number reads, and the plan's name ([`1ea023b`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/1ea023b9facfc137ad6e7dc6b5ba050a5332446b))

## 3.0.30 - 2026-11-15

### Fixes

- Require VPNDetection 5.14.1: a refusal keeps its own message ([`e0069d2`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/e0069d2c01c53d84dac824278c6d5d39b7df7a69))

## 3.0.29 - 2026-11-15

### Fixes

- Require VPNDetection 5.14.0: is_bogon on every answer, and provider_name beside each provider ([`69ebd65`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/69ebd65fef071563c509a9b9a4287b00f2d1e160))

## 3.0.28 - 2026-11-11

### Fixes

- Require VPNDetection 5.13.2: Unlimited, the free plan, never the Unlimited tier ([`0a7b8b4`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/0a7b8b40f853a9e5bcc8bfa81c9878e23857408c))

## 3.0.27 - 2026-11-11

### Fixes

- Require VPNDetection 5.13.1: the free plan's daily trial, never a trial key ([`c530363`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/c530363834f8068afb089768aa0bed199d06f6c1))

## 3.0.26 - 2026-11-11

### Features

- Require VPNDetection 5.13.0: trial_expired on a trial key's answers ([`7b75f89`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/7b75f893a15c5e996415c314c472dd1a42f268e3))

## 3.0.25 - 2026-11-11

### Features

- Require VPNDetection 5.12.2: the Unlimited tier and its terms ([`1d296b4`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/1d296b486d067115208501f527deb0edb5c7ced4))

## 3.0.24 - 2026-11-11

### Fixes

- Require VPNDetection 5.11.1: Retry-After read as sent, no null in an OAuth list ([`62b637f`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/62b637fab591dce05753c1a4e250b9300d396e8c))

## 3.0.23 - 2026-11-07

### Features

- Require VPNDetection 5.11.0: downloads take the build a webhook names ([`cdc50e1`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/cdc50e1632ef62e5ed05a956a9e201d595164117))

## 3.0.22 - 2026-11-06

### Fixes

- Require VPNDetection 5.10.3: the device poll asks nothing at its deadline ([`9032dfd`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/9032dfd0aa747a1419264096e3858f2c8fc8e89e))

## 3.0.21 - 2026-10-29

### Fixes

- Require VPNDetection 5.10.2: enums read by name and dates in ASCII digits alone ([`20c0d9a`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/20c0d9a937fcd102131595b25092aee1d589c40b))

## 3.0.20 - 2026-10-26

### Fixes

- Require VPNDetection 5.10.1: re-pinned to the 2026.10.25 spec ([`774fb7e`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/774fb7ef4920b39b3d2a3632458e44c7cbaf25ec))

## 3.0.19 - 2026-10-25

### Fixes

- Require VPNDetection 5.10.0: block conditions match on Location and Asn ([`ef5e699`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/ef5e699cee3e2e1e587b0fb6f27f31aefed4eb38))

## 3.0.18 - 2026-10-20

### Features

- Require VPNDetection 5.9.0: lookup results carry Location and Asn ([`ae9572d`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/ae9572d44d6f2e5f84e423b6e615fad885ac9a64))

## 3.0.17 - 2026-10-20

### Fixes

- Require VPNDetection 5.8.0: client_id_issued_at is 64-bit ([`b1bc07a`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/b1bc07a60f481a475a8ec7f14a8702d9ff1c8db0))

## 3.0.16 - 2026-10-19

### Fixes

- Require VPNDetection 5.7.0: num_ports and num_proxies in the pubproxy detail ([`f594183`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/f594183743b99d381356665117df8e4f882d2774))

## 3.0.15 - 2026-10-18

### Fixes

- Require VPNDetection 5.6.0: IsPubproxy and the pubproxy detail ([`c7b60cc`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/c7b60cc66cd35f6fcdcae99c2bebaa7ebb8adc88))

## 3.0.14 - 2026-10-17

### Features

- Require VPNDetection 5.5.0: OauthMetadata carries registration_endpoint ([`38dd148`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/38dd1487c61cd7925e34f771249619b70b9392ec))

## 3.0.13 - 2026-10-16

### Fixes

- Require VPNDetection 5.4.4: a key outside ASCII is refused where it is set ([`3210756`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/3210756ad36d28a492d6b72571118a2d1a769595))

## 3.0.12 - 2026-10-13

### Fixes

- Require VPNDetection 5.4.3: OAuth answers it cannot read are retried ([`65cad8e`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/65cad8e9c829f6b903cdc6b2e7cbbb4bdf9928aa))

## 3.0.11 - 2026-10-13

### Fixes

- Require VPNDetection 5.4.2: unreadable answers, Retry-After and keys ([`b97d0f0`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/b97d0f011a13c578a1fbdddec3476206bff31805))

## 3.0.10 - 2026-10-10

### Fixes

- Require VPNDetection 5.4.1: the spec re-pinned to 2026.10.09 ([`da36643`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/da366434c7c454b19183f6163c8ed29a4df6d27e))

## 3.0.9 - 2026-10-05

### Features

- Require VPNDetection 5.4.0: the authorization code sign-in ([`04b3f3b`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/04b3f3bf6d183368c6b4bc8e5b913c96d54e938b))

## 3.0.8 - 2026-10-04

### Fixes

- Require VPNDetection 5.3.3, re-pinned to spec 2026.10.03 ([`42e2e2c`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/42e2e2c589a7835c1b3aaa4c34ae18268b418eb5))

## 3.0.7 - 2026-09-30

### Fixes

- Require VPNDetection 5.3.2: concurrent requests from one visitor share one lookup ([`5cd7dca`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/5cd7dcaf95b5f53e92dfd5e137cb9fdd8d8e08fa))

## 3.0.6 - 2026-09-29

### Fixes

- Require VPNDetection 5.3.1: IPv4-mapped visitors are looked up, not waved through ([`ee52be4`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/ee52be43ae0197b85195c543d47f5de86ee1173b))

## 3.0.5 - 2026-09-27

### Features

- Require VPNDetection 5.3.0: OauthMetadata carries ClientIdMetadataDocumentSupported ([`7b97220`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/7b9722064319b51316356df3f2a3f43837e6fca7))

## 3.0.4 - 2026-09-23

### Fixes

- Raise the VPNDetection floor to 5.2.4 ([`3754e1f`](https://github.com/vpndetection-io/sdk-dotnet-aspnetcore/commit/3754e1fb42249fd080b631839f49785a7a3d9b91))
