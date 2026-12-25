// Boot file for the Jaguar crafts: every kOS core runs the same mission script; its name tag picks the role.
wait until ship:unpacked.
runpath("0:/falcon/mission.ks").
